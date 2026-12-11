using System.Net;

namespace Ordering.API.IntegrationTests.Health;
[Collection(nameof(OrderingApiCollection))]
public class HealthTests(OrderingApiFactory factory)
{
    [Fact]
    public async Task HealthReady_WithRealSqlServer_ReturnsOk()
    {
        // Arrange
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}