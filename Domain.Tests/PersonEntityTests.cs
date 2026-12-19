using Domain;
using Xunit;

namespace Domain.Tests;

public class PersonEntityTests
{
    [Fact]
    public void Constructor_NormalizesValuesAndCreatesIdentity()
    {
        var person = new PersonEntity(" abC ", " Ana ", " Garcia ", "ANA.GARCIA@EXAMPLE.COM", " 1234567 ");

        Assert.NotEqual(Guid.Empty, person.Id);
        Assert.Equal("ABC", person.Code);
        Assert.Equal("Ana", person.FirstName);
        Assert.Equal("Garcia", person.LastName);
        Assert.Equal("ana.garcia@example.com", person.Email);
        Assert.Equal("1234567", person.PhoneNumber);
        Assert.Equal("Ana Garcia", person.FullName);
    }

    public static IEnumerable<object[]> ValidBoundaries()
    {
        yield return new object[] { "code", "abc" };
        yield return new object[] { "code", new string('a', 20) };
        yield return new object[] { "code", " abc " };
        yield return new object[] { "firstName", "ab" };
        yield return new object[] { "firstName", new string('a', 50) };
        yield return new object[] { "firstName", " ab " };
        yield return new object[] { "lastName", "ab" };
        yield return new object[] { "lastName", new string('a', 50) };
        yield return new object[] { "lastName", " ab " };
        yield return new object[] { "email", "a@b.co" };
        yield return new object[] { "email", new string('a', 94) + "@a.com" };
        yield return new object[] { "email", "a.b+tag@example-domain.com" };
        yield return new object[] { "phoneNumber", "1234567" };
        yield return new object[] { "phoneNumber", new string('1', 15) };
        yield return new object[] { "phoneNumber", " 1234567 " };
    }

    [Theory]
    [MemberData(nameof(ValidBoundaries))]
    public void Constructor_AcceptsValidBoundaryValues(string field, string value)
    {
        var person = CreatePerson(field, value);

        var expected = field switch
        {
            "code" => value.Trim().ToUpperInvariant(),
            "email" => value.Trim().ToLowerInvariant(),
            _ => value.Trim()
        };
        Assert.Equal(expected, GetValue(person, field));
    }

    public static IEnumerable<object?[]> InvalidValues()
    {
        foreach (var field in new[] { "code", "firstName", "lastName", "email", "phoneNumber" })
        {
            yield return new object?[] { field, null };
            yield return new object?[] { field, "" };
            yield return new object?[] { field, "   " };
        }

        yield return new object?[] { "code", "ab" };
        yield return new object?[] { "code", new string('a', 21) };
        yield return new object?[] { "firstName", "a" };
        yield return new object?[] { "firstName", new string('a', 51) };
        yield return new object?[] { "lastName", "a" };
        yield return new object?[] { "lastName", new string('a', 51) };
        yield return new object?[] { "email", new string('a', 95) + "@a.com" };
        yield return new object?[] { "email", "invalid" };
        yield return new object?[] { "email", "a@b" };
        yield return new object?[] { "email", "a@b.c" };
        yield return new object?[] { "email", " a@b.com" };
        yield return new object?[] { "email", "a@b.com " };
        yield return new object?[] { "phoneNumber", "123456" };
        yield return new object?[] { "phoneNumber", new string('1', 16) };
    }

    [Theory]
    [MemberData(nameof(InvalidValues))]
    public void Constructor_RejectsInvalidValues(string field, string? value)
    {
        var exception = Assert.Throws<ArgumentException>(() => CreatePerson(field, value));

        Assert.Equal(field, exception.ParamName);
    }

    [Fact]
    public void UpdatePersonalInfo_NormalizesValuesAndPreservesIdentityAndCode()
    {
        var person = CreatePerson();
        var originalId = person.Id;
        var originalCode = person.Code;

        person.UpdatePersonalInfo(" Luis ", " Perez ", "LUIS@EXAMPLE.COM", " 7654321 ");

        Assert.Equal(originalId, person.Id);
        Assert.Equal(originalCode, person.Code);
        Assert.Equal("Luis", person.FirstName);
        Assert.Equal("Perez", person.LastName);
        Assert.Equal("luis@example.com", person.Email);
        Assert.Equal("7654321", person.PhoneNumber);
        Assert.Equal("Luis Perez", person.FullName);
    }

    public static IEnumerable<object?[]> InvalidUpdates() =>
        InvalidValues().Where(item => (string)item[0]! != "code");

    [Theory]
    [MemberData(nameof(InvalidUpdates))]
    public void UpdatePersonalInfo_RejectsInvalidValueWithoutChangingState(string field, string? value)
    {
        var person = CreatePerson();
        var originalId = person.Id;
        var originalCode = person.Code;

        var exception = Assert.Throws<ArgumentException>(() => person.UpdatePersonalInfo(
            field == "firstName" ? value! : "Luis",
            field == "lastName" ? value! : "Perez",
            field == "email" ? value! : "luis@example.com",
            field == "phoneNumber" ? value! : "7654321"));

        Assert.Equal(field, exception.ParamName);
        Assert.Equal(originalId, person.Id);
        Assert.Equal(originalCode, person.Code);
        Assert.Equal("Ana", person.FirstName);
        Assert.Equal("Garcia", person.LastName);
        Assert.Equal("ana@example.com", person.Email);
        Assert.Equal("1234567", person.PhoneNumber);
        Assert.Equal("Ana Garcia", person.FullName);
    }

    private static PersonEntity CreatePerson(string? field = null, string? value = null) => new(
        field == "code" ? value! : "ABC",
        field == "firstName" ? value! : "Ana",
        field == "lastName" ? value! : "Garcia",
        field == "email" ? value! : "ana@example.com",
        field == "phoneNumber" ? value! : "1234567");

    private static string GetValue(PersonEntity person, string field) => field switch
    {
        "code" => person.Code,
        "firstName" => person.FirstName,
        "lastName" => person.LastName,
        "email" => person.Email,
        "phoneNumber" => person.PhoneNumber,
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };
}
