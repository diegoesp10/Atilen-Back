namespace Atilen.Domain.Reschedules;

public enum RescheduleEntryKind
{
    Proposal = 1,
    Message = 2,
    Accepted = 3,
    Declined = 4,
    Withdrawn = 5,
    Cancelled = 6,
    SentToFederation = 7,
    MarkedSent = 8,
    Applied = 9,
    Expired = 10,
}
