namespace WebApi.IntegrationTests;

public class DevelopmentErrorTests : UnexpectedErrorTests
{
    protected override string EnvironmentName => "Development";
}
