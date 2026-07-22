using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using OrderService.Api.Contracts;

namespace OrderService.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public sealed class ApiTests(OrderServiceFactory factory)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task Authentication_handles_registration_login_and_failures()
    {
        using var client = factory.CreateClient();
        var email = $"customer-{Guid.NewGuid():N}@example.test";
        var register = new RegisterRequest(email, "CustomerPassword123!");

        var registration = await client.PostAsJsonAsync("/api/auth/register", register);
        registration.StatusCode.Should().Be(HttpStatusCode.Created, await registration.Content.ReadAsStringAsync());
        (await client.PostAsJsonAsync("/api/auth/register", register)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrong-password"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, register.Password));
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        (await login.Content.ReadFromJsonAsync<AuthResponse>())!.AccessToken.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Order_workflow_enforces_idempotency_ownership_roles_and_restocking()
    {
        using var owner = await CreateCustomerClientAsync();
        using var other = await CreateCustomerClientAsync();
        using var admin = await CreateAuthenticatedClientAsync(OrderServiceFactory.AdminEmail, OrderServiceFactory.AdminPassword);
        var product = (await owner.GetFromJsonAsync<List<ProductResponse>>("/api/products"))![1];
        var request = new CreateOrderRequest([new CreateOrderItemRequest(product.Id, 2)]);

        using var firstMessage = new HttpRequestMessage(HttpMethod.Post, "/api/orders") { Content = JsonContent.Create(request) };
        firstMessage.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var key = firstMessage.Headers.GetValues("Idempotency-Key").Single();
        var created = await owner.SendAsync(firstMessage);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var order = (await created.Content.ReadFromJsonAsync<OrderResponse>(JsonOptions))!;

        (await SendCreateAsync(owner, key, request)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendCreateAsync(owner, key, new CreateOrderRequest([new CreateOrderItemRequest(product.Id, 1)]))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await other.GetAsync($"/api/orders/{order.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await owner.PatchAsJsonAsync($"/api/orders/{order.Id}/status", new { status = "Paid" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.PatchAsJsonAsync($"/api/orders/{order.Id}/status", new { status = "Paid" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await owner.PostAsync($"/api/orders/{order.Id}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await owner.PostAsync($"/api/orders/{order.Id}/cancel", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var productsAfterCancellation = await owner.GetFromJsonAsync<List<ProductResponse>>("/api/products");
        productsAfterCancellation!.Single(item => item.Id == product.Id).StockQuantity.Should().Be(product.StockQuantity);
        var list = await owner.GetFromJsonAsync<PagedResponse<OrderResponse>>("/api/orders?page=1&pageSize=10&status=Cancelled&sortBy=totalAmount&sortDirection=asc", JsonOptions);
        list!.Items.Should().ContainSingle(item => item.Id == order.Id);
    }

    [Fact]
    public async Task Concurrent_orders_never_oversell_stock()
    {
        using var firstCustomer = await CreateCustomerClientAsync();
        using var secondCustomer = await CreateCustomerClientAsync();
        var product = (await firstCustomer.GetFromJsonAsync<List<ProductResponse>>("/api/products"))![2];
        product.StockQuantity.Should().BeGreaterThan(0);
        var request = new CreateOrderRequest([new CreateOrderItemRequest(product.Id, product.StockQuantity)]);

        var responses = await Task.WhenAll(
            SendCreateAsync(firstCustomer, Guid.NewGuid().ToString("N"), request),
            SendCreateAsync(secondCustomer, Guid.NewGuid().ToString("N"), request));

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).Should().Be(1);
        responses.Count(response => response.StatusCode == HttpStatusCode.Conflict).Should().Be(1);
        var products = await firstCustomer.GetFromJsonAsync<List<ProductResponse>>("/api/products");
        products!.Single(item => item.Id == product.Id).StockQuantity.Should().Be(0);
    }

    [Fact]
    public async Task Concurrent_identical_idempotency_keys_create_exactly_one_order()
    {
        using var customer = await CreateCustomerClientAsync();
        var product = (await customer.GetFromJsonAsync<List<ProductResponse>>("/api/products"))![0];
        var key = Guid.NewGuid().ToString("N");
        var request = new CreateOrderRequest([new CreateOrderItemRequest(product.Id, 1)]);

        var responses = await Task.WhenAll(
            SendCreateAsync(customer, key, request),
            SendCreateAsync(customer, key, request));

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).Should().Be(1);
        responses.Count(response => response.StatusCode == HttpStatusCode.OK).Should().Be(1);
        var returnedOrders = await Task.WhenAll(responses.Select(response => response.Content.ReadFromJsonAsync<OrderResponse>(JsonOptions)));
        returnedOrders.Select(order => order!.Id).Distinct().Should().ContainSingle();
        var products = await customer.GetFromJsonAsync<List<ProductResponse>>("/api/products");
        products!.Single(item => item.Id == product.Id).StockQuantity.Should().Be(product.StockQuantity - 1);
    }

    private async Task<HttpClient> CreateCustomerClientAsync()
    {
        var email = $"customer-{Guid.NewGuid():N}@example.test";
        const string password = "CustomerPassword123!";
        using var anonymous = factory.CreateClient();
        var registration = await anonymous.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, password));
        if (!registration.IsSuccessStatusCode)
            throw new HttpRequestException($"Registration failed with {(int)registration.StatusCode}: {await registration.Content.ReadAsStringAsync()}");
        return await CreateAuthenticatedClientAsync(email, password);
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string email, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    private static Task<HttpResponseMessage> SendCreateAsync(HttpClient client, string key, CreateOrderRequest request)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, "/api/orders") { Content = JsonContent.Create(request) };
        message.Headers.Add("Idempotency-Key", key);
        return client.SendAsync(message);
    }
}
