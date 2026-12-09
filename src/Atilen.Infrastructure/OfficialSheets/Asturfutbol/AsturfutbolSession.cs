namespace Atilen.Infrastructure.OfficialSheets.Asturfutbol;

// Cookies de la sesión con la federación (las comparte el HttpClientHandler) y las páginas que ha servido bien. Cuando
// la base de datos dice que toca sesión nueva (otra época), se tiran las cookies y la siguiente petición vuelve a pasar
// por NLogin como cualquier visita nueva.
internal sealed class AsturfutbolSession
{
    private int _epoch = int.MinValue;

    public System.Net.CookieContainer Cookies { get; } = new();
    public int PagesServed { get; private set; }

    public void Use(int epoch)
    {
        if (epoch == _epoch) return;
        if (_epoch != int.MinValue)
        {
            foreach (System.Net.Cookie cookie in Cookies.GetAllCookies()) cookie.Expired = true;
            PagesServed = 0;
        }
        _epoch = epoch;
    }

    public void Served() => PagesServed++;

    // Sesión nueva ya, sin esperar a otra época: para repetir una página que ha llegado vacía.
    public void Reset()
    {
        foreach (System.Net.Cookie cookie in Cookies.GetAllCookies()) cookie.Expired = true;
        PagesServed = 0;
    }
}
