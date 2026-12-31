namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Announces its value each time it's set, also to the same one
/// </summary>
sealed class Carrier<T>(T value) :
    INotifyPropertyChanged
{
    T value = value;

    public T Value
    {
        get => value;
        set
        {
            this.value = value;
            PropertyChanged?.Invoke(this, new(nameof(Value)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
