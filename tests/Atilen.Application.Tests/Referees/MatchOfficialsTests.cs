using System.Reflection;
using Atilen.Application.Referees;
using Atilen.Domain.Referees;
using Atilen.Infrastructure.FootballData.FutbolAsturiano;
using Atilen.Infrastructure.OfficialSheets.Asturfutbol;

namespace Atilen.Application.Tests.Referees;

// Equipo arbitral de cada partido: de la federación y de futbolasturiano.es, cómo se juntan y el árbitro designado.
public class MatchOfficialsTests
{
    [Fact]
    public void The_federation_sheet_lists_the_referee_and_both_assistants()
    {
        var sheet = AsturfutbolPages.ParseSheet(Page("acta-25744748.html"), matchLength: 90)!;

        Assert.Equal("Ramos Cifuentes, Ángel", sheet.Referee);
        Assert.Equal(
            [(OfficialRole.Referee, "Ramos Cifuentes, Ángel"), (OfficialRole.AssistantReferee1, "Caravia González, Yeray"), (OfficialRole.AssistantReferee2, "Marcos García, Fernando")],
            sheet.Officials!.Select(o => (o.Role, o.Name)).ToList());
    }

    [Fact]
    public void Futbolasturiano_lists_its_officials_with_the_slug_of_their_page()
    {
        const string html = """
            <div class="sp-template sp-template-event-officials"><table class="sp-event-officials sp-data-table">
            <thead><tr><th class="data-name">Árbitro</th><th class="data-name">Asistente 1</th><th class="data-name">Asistente 2</th></tr></thead>
            <tbody><tr>
            <td class="data-name"><a href="https://www.futbolasturiano.es/official/sara-ovies-garcia/">Sara Ovies García</a></td>
            <td class="data-name"><a href="https://www.futbolasturiano.es/official/alberto-gil-martinez/">Alberto Gil Martínez</a></td>
            <td class="data-name"><a href="https://www.futbolasturiano.es/official/alvaro-rodriguez-rodriguez/">Álvaro Rodríguez Rodríguez</a></td>
            </tr></tbody></table></div>
            """;

        var officials = EventPageParser.ParseOfficials(html);

        Assert.Equal(
            [
                new MatchOfficialData(OfficialRole.Referee, "Sara Ovies García", "sara-ovies-garcia"),
                new MatchOfficialData(OfficialRole.AssistantReferee1, "Alberto Gil Martínez", "alberto-gil-martinez"),
                new MatchOfficialData(OfficialRole.AssistantReferee2, "Álvaro Rodríguez Rodríguez", "alvaro-rodriguez-rodriguez"),
            ],
            officials);
        Assert.Empty(EventPageParser.ParseOfficials("<html><body>Sin equipo arbitral</body></html>"));
    }

    [Fact]
    public void Both_websites_name_the_same_person_alike()
    {
        Assert.Equal("Sara Ovies García", Referee.DisplayName("Ovies García, Sara"));
        Assert.Equal("Ángel Ramos Cifuentes", Referee.DisplayName("RAMOS CIFUENTES, ÁNGEL"));
        Assert.Equal("David del Valle Prieto", Referee.DisplayName("Del Valle Prieto, David"));
        Assert.Equal("Juan de la Rosa Velasco", Referee.DisplayName("DE LA ROSA VELASCO, JUAN"));
        Assert.Equal(Referee.Normalize("Sara Ovies García"), Referee.Normalize("Ovies García, Sara"));
    }

    [Fact]
    public async Task The_federation_overrides_futbolasturiano_which_only_fills_gaps_and_adds_slugs()
    {
        var store = new InMemoryRefereeStore();
        var writer = new MatchOfficialsWriter(store, TimeProvider.System);
        var matchId = Guid.NewGuid();

        await writer.ApplyAsync(matchId, [new(OfficialRole.Referee, "Sara Ovies García", "sara-ovies-garcia"), new(OfficialRole.AssistantReferee1, "Pepe Pérez")], "futbolasturiano", authoritative: false, default);
        await writer.ApplyAsync(matchId, [new(OfficialRole.Referee, "Ovies García, Sara"), new(OfficialRole.AssistantReferee1, "Gil Martínez, Alberto")], "asturfutbol", authoritative: true, default);
        await writer.ApplyAsync(matchId, [new(OfficialRole.AssistantReferee1, "Otro Nombre")], "futbolasturiano", authoritative: false, default);

        var sara = Assert.Single(store.Referees, r => r.Name == "Sara Ovies García");
        Assert.Equal("sara-ovies-garcia", sara.Slug);
        Assert.Equal(2, store.Officials.Count);
        Assert.Equal("Alberto Gil Martínez", store.Referees.Single(r => r.Id == store.Officials.Single(o => o.Role == OfficialRole.AssistantReferee1).RefereeId).Name);
    }

    [Fact]
    public async Task The_designated_referee_is_kept_apart_and_follows_the_federation_until_the_match()
    {
        var store = new InMemoryRefereeStore();
        var writer = new MatchOfficialsWriter(store, TimeProvider.System);
        var matchId = Guid.NewGuid();

        Assert.Equal(1, await writer.DesignateAsync(matchId, [new(OfficialRole.Referee, "Menéndez Rodríguez, Nicolás")], "asturfutbol", default));
        // Una designación no es una actuación: no cuenta en las cifras de ningún árbitro.
        Assert.Empty(store.Officials);
        Assert.Equal("Nicolás Menéndez Rodríguez", store.Referees.Single(r => r.Id == Assert.Single(store.Designations).RefereeId).Name);

        // La misma persona escrita de otra forma no es un cambio; otra persona, sí.
        Assert.Equal(0, await writer.DesignateAsync(matchId, [new(OfficialRole.Referee, "MENENDEZ RODRIGUEZ, NICOLAS")], "asturfutbol", default));
        Assert.Equal(1, await writer.DesignateAsync(matchId, [new(OfficialRole.Referee, "Santos Díaz, Eva")], "asturfutbol", default));
        Assert.Equal("Eva Santos Díaz", store.Referees.Single(r => r.Id == Assert.Single(store.Designations).RefereeId).Name);

        // Si la federación deja de publicarlo, se retira.
        Assert.Equal(1, await writer.DesignateAsync(matchId, [], "asturfutbol", default));
        Assert.Empty(store.Designations);
    }

    private static string Page(string name)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith("Fixtures." + name, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
