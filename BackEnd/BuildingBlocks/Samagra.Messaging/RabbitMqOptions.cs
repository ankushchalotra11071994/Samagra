// BuildingBlocks/Samagra.Messaging/RabbitMqOptions.cs
//
// Broker connection settings. Shaped like Payment.API/Auth/JwtOptions.cs and
// bound with ValidateDataAnnotations().ValidateOnStart(), so a service with no
// RabbitMq section fails at startup with a clear message instead of throwing
// on the first publish.
//
// No defaults on purpose: nothing here should silently point at localhost in
// Production. Local values live in the git-ignored appsettings.json; see
// appsettings.json.example for the shape.

using System.ComponentModel.DataAnnotations;

namespace Samagra.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    [Required] public string Host { get; init; } = string.Empty;

    [Range(1, 65535)] public int Port { get; init; }

    [Required] public string UserName { get; init; } = string.Empty;

    [Required] public string Password { get; init; } = string.Empty;
}
