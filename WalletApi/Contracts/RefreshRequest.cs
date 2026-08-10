using System.ComponentModel.DataAnnotations;

namespace WalletApi.Contracts;

public record RefreshRequest([Required] string RefreshToken);
