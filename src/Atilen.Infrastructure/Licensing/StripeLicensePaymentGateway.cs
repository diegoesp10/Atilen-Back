using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Atilen.Application.Licensing;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Licensing;

// Pasarela de Stripe (Licensing:Provider = "stripe"), por su API REST sin SDK:
// - Alta: Checkout Session en modo suscripción con la línea de la licencia (la de club o la individual, cantidad 1) y, en
//   la de club, una por cada concepto por cantidad que lleve (licencias de técnico, equipos y ampliaciones de espacio),
//   con los precios configurados (price_...) o, si faltan, los importes de la configuración; si queda prueba o periodo
//   pagado, trial_end para no cobrar hasta entonces.
// - Técnicos, equipos y ampliaciones del espacio de vídeo a mitad de periodo: se cambia la cantidad de su línea; al
//   añadirlos con un periodo pagado, Stripe cobra ya la parte proporcional (always_invoice) con el método de pago guardado
//   y avisa con una factura «subscription_update», que lleva en la metadata de la suscripción qué se cambió
//   («last_change»). Las ampliaciones ya pagadas pasan a una suscripción nueva si se vuelve a contratar con el periodo en
//   marcha.
// - Renovaciones, cancelaciones y cobros fallidos: los gestiona Stripe y avisa por webhook (invoice.paid,
//   invoice.payment_failed, customer.subscription.deleted); la licencia guarda el id de la suscripción y la de la
//   licencia va en su metadata. Los avisos entran en la cola de eventos y se aplican desde allí (StripeEvents).
internal sealed class StripeLicensePaymentGateway(HttpClient http, IOptions<LicensingOptions> options, ILicensingCatalog catalog, TimeProvider clock) : ILicensePaymentGateway
{
    // Stripe exige que trial_end esté al menos 48 h en el futuro.
    private static readonly TimeSpan MinimumTrial = TimeSpan.FromHours(49);

    public string Provider => "stripe";

    public bool RenewsByWebhook => true;

    private StripeOptions Stripe => options.Value.Stripe;

    public async Task<CheckoutSession> BeginCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken)
    {
        var settings = await catalog.GetAsync(cancellationToken);
        var form = new List<KeyValuePair<string, string>>
        {
            new("mode", "subscription"),
            new("locale", "es"),
            new("success_url", Stripe.SuccessUrl),
            new("cancel_url", Stripe.CancelUrl),
            new("client_reference_id", request.LicenseId.ToString()),
            new("allow_promotion_codes", "true"),
            new("billing_address_collection", "required"),
            new("tax_id_collection[enabled]", "true"),
            new("metadata[license_id]", request.LicenseId.ToString()),
            new("metadata[holder]", StripeForm.HolderKey(request.Holder)),
            new("metadata[holder_id]", request.HolderId.ToString()),
            new("subscription_data[metadata][license_id]", request.LicenseId.ToString()),
            new("subscription_data[metadata][holder]", StripeForm.HolderKey(request.Holder)),
            new("subscription_data[metadata][holder_id]", request.HolderId.ToString()),
            new("subscription_data[description]", $"{StripeForm.Subscription(request.Item, request.AddOns)} · {request.HolderName}"),
        };

        var index = 0;
        StripeForm.AddLineItem(form, index++, settings.For(request.Item), request.Interval, 1, request.Currency);
        foreach (var addOn in LicenseAddOns.Items.Where(i => request.AddOns.Quantity(i) > 0))
            StripeForm.AddLineItem(form, index++, settings.For(addOn), request.Interval, request.AddOns.Quantity(addOn), request.Currency);

        if (request.DeferUntil is { } deferUntil)
        {
            var trialEnd = new DateTimeOffset(deferUntil.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var earliest = clock.GetUtcNow() + MinimumTrial;
            form.Add(new("subscription_data[trial_end]", (trialEnd > earliest ? trialEnd : earliest).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));
            form.Add(new("payment_method_collection", "always"));
        }

        if (request.CustomerRef is { Length: > 0 } customer)
            form.Add(new("customer", customer));

        using var json = await SendAsync(HttpMethod.Post, "v1/checkout/sessions", form, cancellationToken);
        var root = json.RootElement;
        return new CheckoutSession(root.GetProperty("id").GetString()!, root.GetProperty("url").GetString()!);
    }

    public async Task<CheckoutResult> GetCheckoutAsync(string sessionId, CancellationToken cancellationToken)
    {
        using var json = await SendAsync(HttpMethod.Get, $"v1/checkout/sessions/{Uri.EscapeDataString(sessionId)}?expand[]=subscription", null, cancellationToken);
        var session = json.RootElement;
        if (Text(session, "status") != "complete") return new CheckoutResult(false, null, null, null);

        string? subscriptionRef = null;
        DateOnly? periodEnd = null;
        if (session.TryGetProperty("subscription", out var subscription) && subscription.ValueKind == JsonValueKind.Object)
        {
            subscriptionRef = Text(subscription, "id");
            if (Text(session, "payment_status") == "paid") periodEnd = PeriodEnd(subscription);
        }
        else if (subscription.ValueKind == JsonValueKind.String)
        {
            subscriptionRef = subscription.GetString();
        }

        return new CheckoutResult(true, subscriptionRef, Text(session, "customer"), periodEnd);
    }

    public async Task CancelRenewalAsync(string subscriptionRef, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(HttpMethod.Post, $"v1/subscriptions/{Uri.EscapeDataString(subscriptionRef)}",
            [new("cancel_at_period_end", "true")], cancellationToken);
    }

    public async Task ResumeRenewalAsync(string subscriptionRef, CancellationToken cancellationToken)
    {
        using var _ = await SendAsync(HttpMethod.Post, $"v1/subscriptions/{Uri.EscapeDataString(subscriptionRef)}",
            [new("cancel_at_period_end", "false")], cancellationToken);
    }

    // Cambia la facturación y lo que lleva aparte sin prorratear: el periodo en curso se queda como está y la próxima
    // factura ya sale con lo nuevo.
    public async Task ChangeRenewalAsync(
        string subscriptionRef, LicenseItem item, BillingInterval interval, LicenseAddOns addOns, CancellationToken cancellationToken)
    {
        var settings = await catalog.GetAsync(cancellationToken);
        var lines = await LinesAsync(subscriptionRef, settings, cancellationToken);
        var form = new List<KeyValuePair<string, string>> { new("proration_behavior", "none") };

        form.Add(new("items[0][id]", lines.Main.Id));
        StripeForm.AddItemPrice(form, 0, settings.For(item), interval, lines.Main.ProductId, settings.Currency);
        if (item == LicenseItem.Club)
        {
            var index = 1;
            foreach (var addOn in LicenseAddOns.Items)
                if (await AddQuantityLineAsync(form, index, lines.AddOn(addOn), addOn, addOns.Quantity(addOn), settings, interval, cancellationToken)) index++;
        }

        using var _ = await SendAsync(HttpMethod.Post, $"v1/subscriptions/{Uri.EscapeDataString(subscriptionRef)}", form, cancellationToken);
    }

    public async Task ChangeAddOnAsync(AddOnChange change, CancellationToken cancellationToken)
    {
        var settings = await catalog.GetAsync(cancellationToken);
        var lines = await LinesAsync(change.SubscriptionRef, settings, cancellationToken);
        var form = StripeForm.MidPeriodForm(change.ChargeNowCents, SubscriptionChanges.For(change.Item));
        await AddQuantityLineAsync(form, 0, lines.AddOn(change.Item), change.Item, change.Quantity, settings, lines.Interval, cancellationToken);

        using var _ = await SendAsync(HttpMethod.Post, $"v1/subscriptions/{Uri.EscapeDataString(change.SubscriptionRef)}", form, cancellationToken);
    }

    public ReceivedWebhook ReadWebhook(string payload, string? signature)
    {
        Verify(payload, signature);
        return StripeEvents.Read(payload);
    }

    // Firma comprobada y evento traducido (lo que hace la cola al aplicarlo); null si no es un evento que importe.
    public LicenseWebhookEvent? ParseWebhook(string payload, string? signature)
    {
        Verify(payload, signature);
        return StripeEvents.Parse(payload);
    }

    private void Verify(string payload, string? signature)
    {
        if (!StripeSignature.IsValid(payload, signature, Stripe.WebhookSecret, clock.GetUtcNow(), TimeSpan.FromSeconds(Stripe.WebhookToleranceSeconds)))
            throw new DomainException(ErrorCode.LicenseWebhookInvalid);
    }

    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, IEnumerable<KeyValuePair<string, string>>? form, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(Stripe.SecretKey))
            throw new InvalidOperationException("Falta Licensing:Stripe:SecretKey para usar la pasarela de Stripe.");

        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Stripe.SecretKey);
        if (!string.IsNullOrWhiteSpace(Stripe.ApiVersion)) request.Headers.Add("Stripe-Version", Stripe.ApiVersion);
        if (form is not null) request.Content = new FormUrlEncodedContent(form);

        using var response = await http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Stripe respondió {(int)response.StatusCode} a {method} {path}: {body}", null, response.StatusCode);
        return JsonDocument.Parse(body);
    }

    // Fin del periodo en curso: en la suscripción (API antigua) o en su primera línea (API 2025-03 en adelante).
    private static DateOnly? PeriodEnd(JsonElement subscription)
    {
        long? end = subscription.TryGetProperty("current_period_end", out var top) && top.ValueKind == JsonValueKind.Number ? top.GetInt64() : null;
        if (end is null && subscription.TryGetProperty("items", out var items)
            && items.GetProperty("data") is { ValueKind: JsonValueKind.Array } data && data.GetArrayLength() > 0
            && data[0].TryGetProperty("current_period_end", out var itemEnd) && itemEnd.ValueKind == JsonValueKind.Number)
            end = itemEnd.GetInt64();
        return end is { } seconds ? DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime) : null;
    }

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private sealed record Line(string Id, string ProductId, int Quantity);

    private sealed record Lines(Line Main, IReadOnlyDictionary<LicenseItem, Line> AddOns, BillingInterval Interval)
    {
        public Line? AddOn(LicenseItem item) => AddOns.GetValueOrDefault(item);
    }

    // Líneas de la suscripción: la de la licencia (la de club o la individual) y, si las hay, las de técnicos, equipos y
    // ampliaciones de espacio. Las suscripciones de antes de las licencias de técnico tienen una sola línea, la de club.
    private async Task<Lines> LinesAsync(string subscriptionRef, LicensingSettings settings, CancellationToken cancellationToken)
    {
        using var json = await SendAsync(HttpMethod.Get, $"v1/subscriptions/{Uri.EscapeDataString(subscriptionRef)}?expand[]=items.data.price.product", null, cancellationToken);
        Line? main = null;
        var addOns = new Dictionary<LicenseItem, Line>();
        var interval = BillingInterval.Monthly;
        foreach (var item in json.RootElement.GetProperty("items").GetProperty("data").EnumerateArray())
        {
            var price = item.GetProperty("price");
            var product = price.GetProperty("product");
            var line = new Line(
                item.GetProperty("id").GetString()!,
                product.ValueKind == JsonValueKind.Object ? Text(product, "id")! : product.GetString()!,
                item.TryGetProperty("quantity", out var quantity) && quantity.ValueKind == JsonValueKind.Number ? quantity.GetInt32() : 1);
            if (LicenseAddOns.Items.FirstOrDefault(i => IsAddOn(price, product, settings, i)) is var addOn and not 0)
            {
                addOns[addOn] = line;
            }
            else
            {
                main ??= line;
                if (price.TryGetProperty("recurring", out var recurring) && Text(recurring, "interval") == "year") interval = BillingInterval.Yearly;
            }
        }
        return new Lines(main ?? throw new InvalidOperationException($"La suscripción {subscriptionRef} no tiene la línea de la licencia."), addOns, interval);
    }

    // Línea de técnicos, de equipos o de ampliaciones de espacio: por su precio de Stripe o por la marca de su producto.
    private static bool IsAddOn(JsonElement price, JsonElement product, LicensingSettings settings, LicenseItem item)
    {
        var configured = settings.For(item);
        var priceId = Text(price, "id");
        if (priceId is not null && (priceId == configured.StripeMonthlyPriceId || priceId == configured.StripeYearlyPriceId)) return true;
        return product.ValueKind == JsonValueKind.Object
            && product.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object
            && Text(metadata, "item") == StripeForm.ItemKey(item);
    }

    // Línea por cantidad (técnicos, equipos o espacio) en una actualización de la suscripción: cambia su cantidad, la quita si se
    // queda en 0 o la crea. Devuelve si ha añadido algo al formulario.
    private async Task<bool> AddQuantityLineAsync(
        List<KeyValuePair<string, string>> form, int index, Line? current, LicenseItem item, int quantity, LicensingSettings settings,
        BillingInterval interval, CancellationToken cancellationToken)
    {
        var key = $"items[{index}]";
        if (current is not null)
        {
            form.Add(new($"{key}[id]", current.Id));
            if (quantity == 0)
            {
                form.Add(new($"{key}[deleted]", "true"));
                return true;
            }
            form.Add(new($"{key}[quantity]", quantity.ToString(CultureInfo.InvariantCulture)));
            StripeForm.AddItemPrice(form, index, settings.For(item), interval, current.ProductId, settings.Currency);
            return true;
        }

        if (quantity == 0) return false;
        var price = settings.For(item);
        var productId = price.StripePriceId(interval) is { Length: > 0 } ? string.Empty : await CreateProductAsync(item, cancellationToken);
        form.Add(new($"{key}[quantity]", quantity.ToString(CultureInfo.InvariantCulture)));
        StripeForm.AddItemPrice(form, index, price, interval, productId, settings.Currency);
        return true;
    }

    private async Task<string> CreateProductAsync(LicenseItem item, CancellationToken cancellationToken)
    {
        using var json = await SendAsync(HttpMethod.Post, "v1/products",
            [new("name", StripeForm.ProductName(item)), new("metadata[item]", StripeForm.ItemKey(item))], cancellationToken);
        return json.RootElement.GetProperty("id").GetString()!;
    }
}
