namespace Atilen.Application.Tests.Support;

// Reloj cuyos temporizadores saltan al momento, para que las esperas entre reintentos (Task.Delay con este reloj) no
// esperen de verdad. FakeTimeProvider no sirve para esto: sus temporizadores solo saltan cuando la prueba avanza el
// tiempo. Con una hora dada, además la deja fija; sin ella, da la hora real.
internal sealed class InstantTimers(DateTimeOffset? now = null) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now ?? base.GetUtcNow();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        base.CreateTimer(callback, state, TimeSpan.Zero, period);
}
