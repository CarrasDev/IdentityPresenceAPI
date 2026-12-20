using Domain;

namespace Application.DTOs.Visits;

public sealed record RegisterEntryResult(VisitEntity Visit, PersonEntity Person);
