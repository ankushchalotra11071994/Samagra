// Services/Payment/Payment.API/Auth/JwtOptions.cs
//
// Payment validates the SAME tokens the monolith issues, so the Issuer,
// Audience and SigningKey must match the monolith's Jwt section.
//
// This is a local copy on purpose (Shipping.API/Auth/JwtOptions.cs ki tarah):
// Samagra.Infrastructure.Identity.JwtOptions would drag the monolith's
// Infrastructure (and its DbContext) into this service, and the one piece of
// shared code allowed here is Samagra.Contracts.

using System.ComponentModel.DataAnnotations;

namespace Payment.API.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required] public string Issuer { get; init; } = string.Empty;
    [Required] public string Audience { get; init; } = string.Empty;
    [Required, MinLength(32)] public string SigningKey { get; init; } = string.Empty;
}
