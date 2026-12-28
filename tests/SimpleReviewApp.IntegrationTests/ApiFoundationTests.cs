using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using SimpleReviewApp.Server.Endpoints;

namespace SimpleReviewApp.IntegrationTests;

public class ApiFoundationTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
    });

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Status_returns_ok()
    {
        var status = await _client.GetFromJsonAsync<StatusResponse>("/api/v1/status", Cancel);

        Assert.Equal("ok", status?.Status);
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_endpoints_report_healthy(string path)
    {
        Assert.Equal("Healthy", await _client.GetStringAsync(path, Cancel));
    }

    [Fact]
    public async Task Unknown_api_route_returns_404_problem_details()
    {
        var response = await _client.GetAsync("/api/v1/does-not-exist", Cancel);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task Swagger_ui_and_api_document_exist_only_in_development(string environment, HttpStatusCode expected)
    {
        using var app = factory.WithWebHostBuilder(b => b.UseEnvironment(environment));
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var page = await client.GetAsync("/swagger/index.html", Cancel);
        var document = await client.GetAsync("/openapi/v1.json", Cancel);

        Assert.Equal(expected, page.StatusCode);
        Assert.Equal(expected, document.StatusCode);
    }

    [Fact]
    public async Task Http_is_redirected_to_https()
    {
        using var httpsApp = factory.WithWebHostBuilder(b => b.UseSetting("https_port", "443"));
        using var client = httpsApp.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/api/v1/status", Cancel);

        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        Assert.Equal("https", response.Headers.Location?.Scheme);
    }
}
