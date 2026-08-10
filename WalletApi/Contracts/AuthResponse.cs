namespace WalletApi.Contracts;

// Token = kısa ömürlü erişim jetonu (JWT). RefreshToken = uzun ömürlü, iptal
// edilebilir jeton; erişim jetonu dolunca yenisini almak için kullanılır.
public record AuthResponse(string Token, DateTimeOffset ExpiresAt, string RefreshToken);
