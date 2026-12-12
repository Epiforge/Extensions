namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Names what a lock of the library guards, for a report of threads deadlocked on such locks
/// </summary>
enum LockKind :
    byte
{
    Access,
    Cache,
    Change,
    Children,
    Lifetime,
    Registry,
    Subscription,
    SyncRoot
}
