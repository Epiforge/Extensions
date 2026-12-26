#if RELEASED_EXPRESSIONS
namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Gives the options of the released version compared with the name 9.0.0 has for the same option
/// </summary>
static class ReleasedObserverOptions
{
    extension(ExpressionObserverOptions options)
    {
        public bool UseObservationAcceleration
        {
            get => options.UseDirectSubscription;
            set => options.UseDirectSubscription = value;
        }
    }
}
#endif
