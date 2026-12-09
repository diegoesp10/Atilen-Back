using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Referees;

public sealed record SyncMatchOfficialsCommand : ICommand<MatchOfficialsSynced>;

public sealed record MatchOfficialsSynced(int FromSheets, int FromProvider, int Looked, int Designated);
