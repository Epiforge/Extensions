namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Something a lambda made and no longer needs, but which copies may still show, as Design/queries.md says: it goes from one to the next as they were made, since a copy of a copy is the younger one, and is disposed of behind the last
/// </summary>
sealed class Kept(CollectionObserver observer, object value, int left)
{
    int passed;

    internal void GoOn()
    {
        while (observer.CopyAfter(passed, left) is { } copy)
        {
            passed = copy.Number;
            if (copy.Keep(this))
                return;
        }
        observer.DisposeOf(value);
    }
}
