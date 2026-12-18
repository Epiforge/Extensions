namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// The records of the objects which refused a handler of an observation, gathered from what the observation and every node it reads are attached to, so that the observation tries again what it is itself attached to rather than the registries being searched for an object (13.3(d))
/// </summary>
sealed class RefusedRecords
{
    internal List<SourceNotificationOwner>? Owners;
    internal List<DirectSubscriptionSource>? Sources;

    internal void Gather(SourceNotificationAttachment? attachment)
    {
        if (attachment is { IsRemoved: false, Owner: { Refused: true } owner })
            (Owners ??= []).Add(owner);
    }

    internal void Gather(object? slot)
    {
        if (slot is DirectSubscriptionAttachment { IsRemoved: false, Source: DirectSubscriptionSource { Refused: true } record })
            (Sources ??= []).Add(record);
    }
}
