namespace DuoVita.Domain;

/// <summary>Terminal lifecycle for one Feature 002 quantity-one proposal.</summary>
public enum ProposalStatus
{
		Pending = 1,
		Confirmed = 2,
		Declined = 3,
		Withdrawn = 4,
		Cancelled = 5,
}
