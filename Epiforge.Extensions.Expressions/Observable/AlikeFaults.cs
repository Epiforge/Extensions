namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Tells whether two faults say the same, since an expression which goes on throwing throws another exception each time
/// </summary>
static class AlikeFaults
{
    internal static bool Are(Exception? one, Exception? other)
    {
        for (; !ReferenceEquals(one, other); (one, other) = (one.InnerException, other.InnerException))
        {
            if (one is null || other is null || one.GetType() != other.GetType())
                return false;
            if (one is EvaluationFaultException { Element: var element })
            {
                if (!Alike.Are(element, ((EvaluationFaultException)other).Element) && !Alike.Stay(element, ((EvaluationFaultException)other).Element))
                    return false;
                continue;
            }
            if (one is AggregateException { InnerExceptions: var those })
            {
                var others = ((AggregateException)other).InnerExceptions;
                if (those.Count != others.Count)
                    return false;
                for (var i = 0; i < those.Count; ++i)
                    if (!Are(those[i], others[i]))
                        return false;
                if (those.All(static inner => inner is EvaluationFaultException))
                    return true;
            }
            if (!HaveOneMessage(one, other))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Compares the messages, which are the app's code and may throw too
    /// </summary>
    static bool HaveOneMessage(Exception one, Exception other)
    {
        try
        {
            return one.Message == other.Message;
        }
        catch
        {
            return false;
        }
    }
}
