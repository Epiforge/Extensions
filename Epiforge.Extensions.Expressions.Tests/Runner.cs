namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Somebody in a race, whose time can still be corrected
/// </summary>
sealed class Runner(string? name, int minutes) :
    INotifyPropertyChanged
{
    Runner? friend;
    int minutes = minutes;
    string? name = name;
    int timesAsked;

    event PropertyChangedEventHandler? propertyChanged;

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            if (Refuses)
                throw new InvalidOperationException("doesn't want to be heard");
            propertyChanged += value;
        }
        remove => propertyChanged -= value;
    }

    /// <summary>
    /// Whether it throws when somebody wants to hear it
    /// </summary>
    internal bool Refuses { get; init; }

    /// <summary>
    /// What happens each time somebody asks for the minutes
    /// </summary>
    public Action? Asked { get; set; }

    public Runner? Friend
    {
        get => friend;
        set
        {
            friend = value;
            Announce(nameof(Friend));
        }
    }

    /// <summary>
    /// Whether anybody still listens
    /// </summary>
    public bool IsHeard =>
        propertyChanged is not null;

    public int Minutes
    {
        get
        {
            Asked?.Invoke();
            return minutes;
        }
        set
        {
            if (minutes == value)
                return;
            minutes = value;
            Announce(nameof(Minutes));
        }
    }

    public string? Name
    {
        get => name;
        set
        {
            name = value;
            Announce(nameof(Name));
        }
    }

    public ObservableCollection<int> Splits { get; } = [];

    public int TimesAsked
    {
        get => timesAsked;
        set
        {
            timesAsked = value;
            Announce(nameof(TimesAsked));
        }
    }

    void Announce(string propertyName) =>
        propertyChanged?.Invoke(this, new(propertyName));

    public override string ToString() =>
        $"{Name} {minutes}";
}
