namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Runners who start together, in a list which may itself be exchanged
/// </summary>
sealed class Team(IEnumerable<Runner>? runners = null) :
    INotifyPropertyChanged
{
    IEnumerable<Runner>? runners = runners;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// What happens each time somebody asks for the runners
    /// </summary>
    public Action? Asked { get; set; }

    /// <summary>
    /// Whether anybody still listens
    /// </summary>
    public bool IsHeard =>
        PropertyChanged is not null;

    public IEnumerable<Runner>? Runners
    {
        get
        {
            Asked?.Invoke();
            return runners;
        }
        set
        {
            runners = value;
            PropertyChanged?.Invoke(this, new(nameof(Runners)));
        }
    }
}
