namespace WalletApi.Domain;

// Uzun ömürlü, iptal edilebilir yenileme jetonu. Jetonun kendisi saklanmaz;
// yalnızca hash'i tutulur — veritabanı sızsa bile kullanılabilir bir jeton çıkmaz.
public class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public User? User { get; set; }

    // Jetonun SHA-256 hash'i (onaltılık). Yüksek entropili olduğu için hızlı
    // bir hash yeterli; yavaş PBKDF2 yalnızca düşük entropili şifreler içindir.
    public required string TokenHash { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    // Doluysa jeton artık geçerli değil: ya döndürüldü (rotate) ya da iptal edildi.
    public DateTimeOffset? RevokedAt { get; set; }

    // Rotasyonda bu jetonun yerine geçen jetonun kimliği (izleme/denetim için).
    public Guid? ReplacedByTokenId { get; set; }

    public bool IsActive => RevokedAt is null && ExpiresAt > DateTimeOffset.UtcNow;
}
