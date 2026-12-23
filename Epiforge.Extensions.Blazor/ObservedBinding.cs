namespace Epiforge.Extensions.Blazor;

sealed class ObservedBinding<T>(LambdaExpression valueAccessor, object? root, MemberPath? path) :
    IObservedBinding<T>
{
    public T Value
    {
        get
        {
            if (path is null)
                return (T)root!;
            return path.Steps[^1].Read<T>(ReadTarget(path.Steps));
        }
        set
        {
            if (path is null || !path.IsWritable)
                throw new InvalidOperationException($"Unable to set the value of '{valueAccessor}'. The target is read-only.");
            path.Write(ReadTarget(path.Steps)!, value);
        }
    }

    /// <summary>
    /// Reads the object from which the last member is read, or <see langword="null"/> where that is a nullable holding no value
    /// </summary>
    object? ReadTarget(MemberPath[] steps)
    {
        var target = root;
        for (var i = 0; ; ++i)
        {
            if (target is null && !steps[i].IsOfNullable)
                throw new NullReferenceException();
            if (i == steps.Length - 1)
                return target;
            target = steps[i].Read(target);
        }
    }
}
