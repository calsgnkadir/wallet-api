using System.Net;
using System.Net.Http.Json;
using WalletApi.Contracts;

namespace WalletApi.Tests;

public class RefreshTokenTests : IClassFixture<WalletApiFactory>
{
    private readonly WalletApiFactory _factory;

    public RefreshTokenTests(WalletApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Login_ErisimVeYenilemeJetonuBirlikteDoner()
    {
        var (client, auth) = await RegisterAndLoginAsync();

        Assert.False(string.IsNullOrWhiteSpace(auth.Token));
        Assert.False(string.IsNullOrWhiteSpace(auth.RefreshToken));
        _ = client;
    }

    [Fact]
    public async Task Refresh_YeniBirErisimJetonuVerir()
    {
        var (client, auth) = await RegisterAndLoginAsync();

        var response = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = auth.RefreshToken });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshed = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.False(string.IsNullOrWhiteSpace(refreshed!.Token));
    }

    [Fact]
    public async Task Refresh_YenilemeJetonunuDondurur()
    {
        var (client, auth) = await RegisterAndLoginAsync();

        var refreshed = await (await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = auth.RefreshToken }))
            .Content.ReadFromJsonAsync<AuthResponse>();

        // Rotasyon: yeni yenileme jetonu eskisinden farklı olmalı.
        Assert.NotEqual(auth.RefreshToken, refreshed!.RefreshToken);
    }

    [Fact]
    public async Task Refresh_EskiJetonRotasyonSonrasiCalismaz()
    {
        var (client, auth) = await RegisterAndLoginAsync();

        await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = auth.RefreshToken });

        // Aynı (artık döndürülmüş) jetonla ikinci deneme reddedilmeli.
        var reuse = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = auth.RefreshToken });

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
    }

    [Fact]
    public async Task Refresh_EskiJetonYenidenKullanilirsaZincirinTamamiIptalOlur()
    {
        var (client, auth) = await RegisterAndLoginAsync();

        // Normal rotasyon: yeni jeton al.
        var rotated = await (await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = auth.RefreshToken }))
            .Content.ReadFromJsonAsync<AuthResponse>();

        // Eski (çalınmış gibi) jetonu yeniden kullan: yeniden kullanım tespiti tetiklenir.
        await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = auth.RefreshToken });

        // Tespit sonrası, geçerli görünen yeni jeton da artık çalışmamalı.
        var afterReuse = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = rotated!.RefreshToken });

        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Logout_YenilemeJetonunuIptalEder()
    {
        var (client, auth) = await RegisterAndLoginAsync();

        var logout = await client.PostAsJsonAsync(
            "/api/auth/logout", new { refreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var afterLogout = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = auth.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task Logout_BilinmeyenJetonIcinDe204Doner()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/logout", new { refreshToken = "0".PadLeft(64, '0') });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_GecersizJetonReddedilir()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = "gecersiz-jeton" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<(HttpClient Client, AuthResponse Auth)> RegisterAndLoginAsync()
    {
        var client = _factory.CreateClient();
        var email = $"kullanici-{Guid.NewGuid():N}@example.com";

        await client.PostAsJsonAsync("/api/auth/register", new { email, password = "GucluSifre123" });

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "GucluSifre123" });
        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>();

        return (client, auth!);
    }
}
