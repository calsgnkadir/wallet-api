namespace WalletApi.Auth;

public interface IRefreshTokenService
{
    // Yeni bir yenileme jetonu üretir ve hash'ini saklar; düz metni döndürür.
    // Çağıranın SaveChanges'i ile aynı işlemde yazılır.
    Task<string> IssueAsync(Guid userId, CancellationToken ct = default);

    // Sunulan jetonu doğrular ve döndürür (rotate): geçerliyse eskisini iptal edip
    // yenisini üretir. Geçersiz/süresi dolmuş/yeniden kullanılmışsa null döner.
    Task<RefreshResult?> RotateAsync(string refreshToken, CancellationToken ct = default);

    // Jetonu iptal eder (logout). Bulunamazsa sessizce geçer.
    Task RevokeAsync(string refreshToken, CancellationToken ct = default);
}

public record RefreshResult(Guid UserId, string NewRefreshToken);
