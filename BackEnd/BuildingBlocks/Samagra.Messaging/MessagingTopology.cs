// BuildingBlocks/Samagra.Messaging/MessagingTopology.cs
//
// Exchange ke naam aur queue-naam ka niyam ek jagah, taaki publisher aur
// consumer alag na ho jaayein. Samagra.Contracts ke ShippingQueues/PaymentQueues
// jaisa constants class yahan jaanbujh ke nahi hai: Service Bus mein ek event =
// ek queue thi, par topic exchange ke saath queue ka naam consumer decide karta
// hai (<service>.<event>), publisher sirf routing key bhejta hai. Do jagah naam
// likhne se wahi drift hota jisse bachna tha.

using System.Text;

namespace Samagra.Messaging;

public static class MessagingTopology
{
    /// <summary>Saare domain events isi topic exchange se jaate hain.</summary>
    public const string EventsExchange = "samagra.events";

    /// <summary>Jo message handler reject kar de, woh yahan aata hai.</summary>
    public const string DeadLetterExchange = "samagra.dlx";

    /// <summary>Routing key = event ka type name, e.g. "OrderPlaced".</summary>
    public static string RoutingKeyFor<T>() => typeof(T).Name;

    /// <summary>"payment" + OrderPlaced -> "payment.order-placed".</summary>
    public static string QueueFor<T>(string serviceName) =>
        $"{serviceName}.{ToKebabCase(typeof(T).Name)}";

    /// <summary>Us queue ka dead-letter queue.</summary>
    public static string DeadLetterQueueFor(string queueName) => $"{queueName}.dlq";

    internal static string ToKebabCase(string name)
    {
        var sb = new StringBuilder(name.Length + 4);

        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];

            if (char.IsUpper(c))
            {
                if (i > 0) sb.Append('-');
                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
