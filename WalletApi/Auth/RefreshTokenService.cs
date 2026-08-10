using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WalletApi.Data;
using WalletApi.Domain;
using WalletApi.Services;

namespace WalletApi.Auth;

public class RefreshTokenService : IRefreshTokenService
{
    private readonly WalletDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly RefreshTokenOptions _options;

    public RefreshTokenService(
        WalletDbContext db, IAuditLogger audit, IOptions<RefreshTokenOptions> options)
    {
        _db = db;
        _audit = audit;
        _options = options.Value;
    }

    public Task<string> IssueAsync(Guid userId, CancellationToken ct = default)
    {
        var (token, _) = Create(userId);
        return Task.FromResult(token);
    }

    public async Task<RefreshResult?> RotateAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = Hash(refreshToken);
        var stored = await _db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored is null)
        {
            return null;
        }

        // İptal edilmiş bir jetonun yeniden sunulması: jeton çalınmış olabilir.
        // Kullanıcının tüm etkin jetonlarını iptal edip olayı denetime yazıyoruz.
        if (stored.RevokedAt is not null)
        {
            await RevokeAllActiveAsync(stored.UserId, ct);
            _audit.Record(AuditAction.TokenReuseDetected, AuditOutcome.Failure, stored.UserId, stored.Id);
            await _db.SaveChangesAsync(ct);
            return null;
        }

        if (stored.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return null;
        }

        // Rotasyon: eskisini iptal et, yenisini üret, ikisini bağla.
        var (newToken, newEntity) = Create(stored.UserId);

        stored.RevokedAt = DateTimeOffset.UtcNow;
        stored.ReplacedByTokenId = newEntity.Id;

        _audit.Record(AuditAction.TokenRefreshed, AuditOutcome.Success, stored.UserId, newEntity.Id);
        await _db.SaveChangesAsync(ct);

        return new RefreshResult(stored.UserId, newToken);
    }

    public async Task RevokeAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = Hash(refreshToken);
        var stored = await _db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored is null || stored.RevokedAt is not null)
        {
            return;
        }

        stored.RevokedAt = DateTimeOffset.UtcNow;
        _audit.Record(AuditAction.LoggedOut, AuditOutcome.Success, stored.UserId, stored.Id);
        await _db.SaveChangesAsync(ct);
    }

    private async Task RevokeAllActiveAsync(Guid userId, CancellationToken ct)
    {
        var active = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(ct);

        foreach (var token in active)
        {
            token.RevokedAt = DateTimeOffset.UtcNow;
        }
    }

    // Düz metin jetonu üretir, hash'li satırı ekler (henüz kaydetmez) ve ikisini döndürür.
    private (string Token, RefreshToken Entity) Create(Guid userId)
    {
        var raw = RandomNumberGenerator.GetBytes(32);
        var token = Convert.ToHexString(raw);

        var entity = new RefreshToken
        {
            UserId = userId,
            TokenHash = Hash(token),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(_options.ExpiryDays)
        };

        _db.RefreshTokens.Add(entity);
        return (token, entity);
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
