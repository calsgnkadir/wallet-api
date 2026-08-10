using Microsoft.EntityFrameworkCore;
using WalletApi.Data.Converters;
using WalletApi.Domain;

namespace WalletApi.Data;

public class WalletDbContext : DbContext
{
    private const string SqliteProviderName = "Microsoft.EntityFrameworkCore.Sqlite";

    public WalletDbContext(DbContextOptions<WalletDbContext> options)
        : base(options)
    {
    }

    // Her DbSet bir tabloya karşılık gelir.
    public DbSet<User> Users => Set<User>();

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<Transaction> Transactions => Set<Transaction>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // PostgreSQL DateTimeOffset'i (timestamptz) yerel olarak destekler; dönüşüm
        // yalnızca bu tipi tanımayan SQLite için gerekli (testler onu kullanır).
        // Sağlayıcıyı adıyla kontrol ediyoruz ki üretim projesi SQLite paketine
        // bağımlı olmasın ve o sürücü imaja hiç girmesin.
        if (Database.ProviderName == SqliteProviderName)
        {
            configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(user =>
        {
            user.HasKey(u => u.Id);

            user.Property(u => u.Email)
                .IsRequired()
                .HasMaxLength(256);

            // Aynı e-posta ile ikinci kayıt açılamaz (veritabanı seviyesinde garanti).
            user.HasIndex(u => u.Email).IsUnique();

            user.Property(u => u.PasswordHash)
                .IsRequired();

            // Enum'ı veritabanına 0/1 yerine "User"/"Admin" olarak yaz: okunabilir kalsın.
            user.Property(u => u.Role)
                .HasConversion<string>()
                .HasMaxLength(20);
        });

        modelBuilder.Entity<Account>(account =>
        {
            account.HasKey(a => a.Id);

            account.HasOne(a => a.User)
                .WithOne()
                .HasForeignKey<Account>(a => a.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // Kullanıcı başına tek cüzdan hesabı.
            account.HasIndex(a => a.UserId).IsUnique();

            account.Property(a => a.Balance)
                .HasPrecision(18, 2);

            account.Property(a => a.Currency)
                .IsRequired()
                .HasMaxLength(3);

            // Güncelleme sorgusunun WHERE'ine eklenir: değer değiştiyse satır bulunamaz
            // ve EF Core DbUpdateConcurrencyException fırlatır.
            account.Property(a => a.RowVersion)
                .IsConcurrencyToken();
        });

        modelBuilder.Entity<Transaction>(transaction =>
        {
            transaction.HasKey(t => t.Id);

            transaction.HasOne(t => t.Account)
                .WithMany()
                .HasForeignKey(t => t.AccountId)
                .OnDelete(DeleteBehavior.Cascade);

            transaction.Property(t => t.Type)
                .HasConversion<string>()
                .HasMaxLength(20);

            transaction.Property(t => t.Amount)
                .HasPrecision(18, 2);

            transaction.Property(t => t.BalanceAfter)
                .HasPrecision(18, 2);

            transaction.Property(t => t.Description)
                .HasMaxLength(256);

            // Hesap geçmişi tarih sırasına göre sorgulanır.
            transaction.HasIndex(t => new { t.AccountId, t.CreatedAt });
        });

        modelBuilder.Entity<IdempotencyRecord>(record =>
        {
            record.HasKey(r => r.Id);

            record.Property(r => r.Key).IsRequired().HasMaxLength(128);
            record.Property(r => r.Endpoint).IsRequired().HasMaxLength(256);
            record.Property(r => r.RequestHash).IsRequired().HasMaxLength(64);

            // Anahtarı sahibiyle birlikte benzersiz kılar. Aynı anda gelen iki
            // istekten yalnızca biri kaydı oluşturabilir; yarışı veritabanı çözer.
            record.HasIndex(r => new { r.UserId, r.Key }).IsUnique();
        });

        modelBuilder.Entity<AuditEvent>(auditEvent =>
        {
            auditEvent.HasKey(e => e.Id);

            auditEvent.Property(e => e.Action).HasConversion<string>().HasMaxLength(30);
            auditEvent.Property(e => e.Outcome).HasConversion<string>().HasMaxLength(10);
            auditEvent.Property(e => e.Amount).HasPrecision(18, 2);
            auditEvent.Property(e => e.IpAddress).HasMaxLength(45);
            auditEvent.Property(e => e.UserAgent).HasMaxLength(512);
            auditEvent.Property(e => e.Details).HasMaxLength(512);

            // Denetim en çok "şu kullanıcı ne yaptı" ve "şu tarihte ne oldu"
            // sorularıyla okunur.
            auditEvent.HasIndex(e => e.OccurredAt);
            auditEvent.HasIndex(e => new { e.UserId, e.OccurredAt });
        });

        modelBuilder.Entity<RefreshToken>(refreshToken =>
        {
            refreshToken.HasKey(t => t.Id);

            refreshToken.HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            refreshToken.Property(t => t.TokenHash).IsRequired().HasMaxLength(64);

            // Hesaplanan özellik; sütun olmamalı.
            refreshToken.Ignore(t => t.IsActive);

            // Doğrulama jetonu hash'iyle aranır; benzersiz olmalı.
            refreshToken.HasIndex(t => t.TokenHash).IsUnique();
            refreshToken.HasIndex(t => t.UserId);
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Değişen her hesabın jetonunu tazele; eski değer WHERE'de kullanıldığı için
        // araya giren başka bir güncelleme varsa bu kayıt çakışma olarak yakalanır.
        foreach (var entry in ChangeTracker.Entries<Account>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.RowVersion = Guid.NewGuid();
            }
        }

        // Denetim kaydı yalnızca eklenebilir. Uygulamanın herhangi bir yerindeki
        // bir hata bile geçmişi düzeltemesin diye burada durduruyoruz;
        // veritabanı tarafında ayrıca bir tetikleyici aynı kuralı uygular.
        foreach (var entry in ChangeTracker.Entries<AuditEvent>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException(
                    "Denetim kayıtları değiştirilemez veya silinemez.");
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
