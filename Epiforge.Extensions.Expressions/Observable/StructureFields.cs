namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Reads which fields a structure has, by which the library tells what a value of it holds
/// </summary>
static class StructureFields
{
    /// <summary>
    /// Whether the program was compiled into a form which no longer has the metadata it was made from, so that the runtime shows only the fields kept in it, read only where the runtime cannot generate code
    /// </summary>
    static class Metadata
    {
        internal static readonly bool IsLeftOut = OwedInterrupts.Once(static () => !typeof(StructureFields).HasMetadataToken());
    }

    /// <summary>
    /// Gets whether the runtime may show fewer fields than a structure has, which it never does where it can generate code, nor anywhere it reads the metadata the program was made with
    /// </summary>
    internal static bool AnyMayBeUnseen =>
        !RuntimeFeature.IsDynamicCodeSupported && Metadata.IsLeftOut;

    /// <summary>
    /// Determines whether the runtime may show fewer fields than a structure has, some of them or none, with nothing to say so: any structure where it may of any, but for those kept by <see cref="Of"/>
    /// </summary>
    internal static bool MayBeUnseen(Type type) =>
        AnyMayBeUnseen && type != typeof(DictionaryEntry) && !(type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>) || typeof(ITuple).IsAssignableFrom(type) && type.Assembly == typeof(ValueTuple).Assembly));

    /// <summary>
    /// Yields the fields of a structure which the runtime shows: every one where the program was not compiled ahead of time; where it was, as by Native AOT, every one of a tuple, of a pair and of a <see cref="DictionaryEntry"/>, which are kept here, and of any other structure those the program keeps for reflection, perhaps some or none
    /// </summary>
    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields, typeof(DictionaryEntry))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields, typeof(KeyValuePair<,>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, typeof(ValueTuple<>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, typeof(ValueTuple<,>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, typeof(ValueTuple<,,>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, typeof(ValueTuple<,,,>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, typeof(ValueTuple<,,,,>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, typeof(ValueTuple<,,,,,>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, typeof(ValueTuple<,,,,,,>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, typeof(ValueTuple<,,,,,,,>))]
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "A known limit, which the readme states: compiled ahead of time, a structure can show fewer fields than it has, unless the app keeps them, so it can be taken for another of its type which holds something else")]
    internal static FieldInfo[] Of(Type type) =>
        type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
}
