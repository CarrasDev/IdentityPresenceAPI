using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Domain;

namespace WebApi.DTOs;

public sealed record VisitResponse(
    [property: JsonRequired] Guid Id,
    [property: JsonRequired] Guid PersonId,
    [property: JsonRequired] DateTime EntryTime,
    [property: JsonRequired] DateTime? ExitTime,
    [property: JsonRequired, Required] PersonResponse Person,
    [property: JsonRequired] bool IsActive,
    [property: JsonRequired] TimeSpan? Duration)
{
    public static VisitResponse From(VisitEntity visit, PersonEntity person) => new(
        visit.Id, visit.PersonId, visit.EntryTime, visit.ExitTime,
        new PersonResponse(person.Id, person.Code, person.FirstName, person.LastName, person.Email, person.PhoneNumber, person.FullName),
        visit.isActive, visit.Duration);
}

public sealed record PersonResponse(
    [property: JsonRequired] Guid Id,
    [property: JsonRequired, Required] string Code,
    [property: JsonRequired, Required] string FirstName,
    [property: JsonRequired, Required] string LastName,
    [property: JsonRequired, Required] string Email,
    [property: JsonRequired, Required] string PhoneNumber,
    [property: JsonRequired, Required] string FullName);
