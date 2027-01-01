using MediatR;

namespace SupportDesk.Feedback.Contracts;

public record AgentRating(Guid? AgentId, int Count, double Average);

/// <summary>Average customer rating per agent, for tickets rated in this period.</summary>
public record GetAgentRatingsQuery(DateTime FromUtc, DateTime ToUtc) : IRequest<IReadOnlyList<AgentRating>>;
