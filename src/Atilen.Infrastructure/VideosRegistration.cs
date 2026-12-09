using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Licensing;
using Atilen.Infrastructure.Jobs;
using Atilen.Infrastructure.Licensing;
using Atilen.Infrastructure.Videos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure;

internal static class VideosRegistration
{
    public static void AddVideos(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<VideoOptions>()
            .Bind(configuration.GetSection(VideoOptions.SectionName));
        services.AddOptions<VideoProcessingOptions>()
            .Bind(configuration.GetSection(VideoProcessingOptions.SectionName));
        services.AddOptions<HighlightOptions>()
            .Bind(configuration.GetSection(HighlightOptions.SectionName));
        services.AddOptions<VideoAnalysisOptions>()
            .Bind(configuration.GetSection(VideoAnalysisOptions.SectionName));
        services.AddOptions<Atilen.Application.Passes.PassOptions>()
            .Bind(configuration.GetSection(Atilen.Application.Passes.PassOptions.SectionName));

        // Licencias por equipo: planes, precios, prueba y pasarela («mock» = pago simulado, «stripe»).
        services.AddOptions<LicensingOptions>()
            .Bind(configuration.GetSection(LicensingOptions.SectionName));
        if (configuration.GetValue<string>($"{LicensingOptions.SectionName}:Provider") == LicensingOptions.StripeProvider)
        {
            services.AddHttpClient<ILicensePaymentGateway, StripeLicensePaymentGateway>((sp, client) =>
            {
                var stripe = sp.GetRequiredService<IOptions<LicensingOptions>>().Value.Stripe;
                client.BaseAddress = new Uri(stripe.ApiBaseUrl.EndsWith('/') ? stripe.ApiBaseUrl : stripe.ApiBaseUrl + "/");
                client.Timeout = TimeSpan.FromSeconds(30);
            });
            services.AddScoped<IPaymentSimulator, DisabledPaymentSimulator>();
        }
        else
        {
            services.AddScoped<MockPaymentGateway>();
            services.AddScoped<ILicensePaymentGateway>(sp => sp.GetRequiredService<MockPaymentGateway>());
            services.AddScoped<IPaymentSimulator>(sp => sp.GetRequiredService<MockPaymentGateway>());
        }

        // Cola de avisos de la pasarela; el proceso que los aplica va en AddBackgroundWork.
        services.AddScoped<IPaymentEventInbox, PaymentEventInbox>();
        services.AddSingleton<PaymentEventSignal>();
        services.AddSingleton<IPaymentEventSignal>(sp => sp.GetRequiredService<PaymentEventSignal>());

        services.AddMemoryCache();
        // Los archivos de los vídeos, siempre en Cloudflare R2 (Videos:Storage:R2). Solo el servicio de vídeo los toca (sube,
        // sirve, comprime y borra) y solo él comprueba la configuración al arrancar (AddVideoStorageCheck): la API no tiene
        // la clave del bucket ni ninguna ruta que la use, así que nunca crea el almacén.
        services.AddOptions<VideoStorageOptions>().Bind(configuration.GetSection(VideoStorageOptions.SectionName));
        services.AddSingleton<IValidateOptions<VideoStorageOptions>, VideoStorageOptionsValidator>();
        services.AddSingleton<R2VideoStorage>();
        services.AddSingleton<IVideoStorage>(sp => sp.GetRequiredService<R2VideoStorage>());
        services.AddSingleton<IVideoTickets, MemoryVideoTickets>();
        // El mismo ffmpeg comprime los vídeos y recorta las jugadas.
        services.AddSingleton<FfmpegTranscoder>();
        services.AddSingleton<IVideoTranscoder>(sp => sp.GetRequiredService<FfmpegTranscoder>());
        services.AddSingleton<IVideoClipper>(sp => sp.GetRequiredService<FfmpegTranscoder>());
        services.AddSingleton<IVideoProcessingSignal, VideoProcessingSignal>();
        services.AddSingleton<IHighlightRenderSignal, HighlightRenderSignal>();
        // El analizador de vídeo (Atilen.Analisis) lo lanza el trabajador de análisis desde el equipo con la GPU
        // (AddAnalysisWorker); el servicio de vídeo le reparte la cola por /media/analyzer y la API solo lee el resultado.
        services.AddSingleton<IAnalyzerVideoLinks, AnalyzerVideoLinks>();
        services.AddSingleton<IVideoJobLog, VideoJobLog>();
        services.AddSingleton<IPaymentGateway, FakePaymentGateway>();
        services.AddSingleton<Atilen.Application.Passes.IClubPayoutProvider, Atilen.Infrastructure.Passes.SimulatedPayoutProvider>();
    }
}
