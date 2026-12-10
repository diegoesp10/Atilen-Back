namespace Atilen.Domain.Coaches;

public interface ICoachQualificationStore
{
    Task<CoachQualification?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CoachQualification>> GetByCoachAsync(Guid coachId, CancellationToken cancellationToken = default);
    Task<int> CountByCoachAsync(Guid coachId, CancellationToken cancellationToken = default);
    void Add(CoachQualification qualification);
    void Remove(CoachQualification qualification);
}
