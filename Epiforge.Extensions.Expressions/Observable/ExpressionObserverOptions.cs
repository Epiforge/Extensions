namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Says what observers dispose of and how, for code which can't be marked with <see cref="DisposeWhenDiscardedAttribute"/>, and what is done to lambdas before they are read
/// </summary>
/// <remarks>
/// An observer copies these options when it is made, so a change of them afterwards reaches only those made after it.
/// </remarks>
public class ExpressionObserverOptions
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExpressionObserverOptions"/> class
    /// </summary>
    public ExpressionObserverOptions()
    {
    }

    internal ExpressionObserverOptions(ExpressionObserverOptions options)
    {
        BlockOnAsyncDisposal = options.BlockOnAsyncDisposal;
        DisposeConstructedObjects = options.DisposeConstructedObjects;
        Optimizer = options.Optimizer;
        PreferAsyncDisposal = options.PreferAsyncDisposal;
        UseObservationAcceleration = options.UseObservationAcceleration;
        constructors = [.. options.constructors];
        methods = new(options.methods, Declarations.Comparer);
    }

    static readonly bool isAccelerating = !AppContext.TryGetSwitch("Epiforge.Extensions.Expressions.UseObservationAcceleration", out var isOn) || isOn;

    readonly List<(Type Type, Type[] Parameters)> constructors = [];
    readonly HashSet<MethodInfo> methods = new(Declarations.Comparer);

    /// <summary>
    /// Gets/sets whether whoever makes a change waits for what is disposed of asynchronously because of it; the default is <c>false</c>
    /// </summary>
    public bool BlockOnAsyncDisposal { get; set; }

    /// <summary>
    /// Gets/sets whether what expressions make with <c>new</c> is disposed of, whatever its type; the default is <c>true</c>
    /// </summary>
    public bool DisposeConstructedObjects { get; set; } = true;

    /// <summary>
    /// Gets/sets a method which is given each lambda before it is read, and yields the one to be read in its place; the default is <c>null</c>
    /// </summary>
    /// <remarks>
    /// It is asked once for each lambda expression, or more often if several threads meet at it. It is also given lambdas the library makes itself, and a lambda over a dictionary's keys and values as one over their pair. Queries are shared if the lambdas it yields are equal.
    /// </remarks>
    public Func<Expression, Expression>? Optimizer { get; set; }

    /// <summary>
    /// Gets/sets whether what can be disposed of either way is disposed of asynchronously; the default is <c>true</c>
    /// </summary>
    /// <remarks>
    /// <see cref="IAsyncDisposable.DisposeAsync"/> is called on the thread which made the change, unless that is to wait and has a synchronization context, or a task scheduler of its own: then it is called on the thread pool.
    /// </remarks>
    public bool PreferAsyncDisposal { get; set; } = true;

    /// <summary>
    /// Gets/sets whether each lambda is compiled into one function which observes all it reads; the default is <c>true</c>
    /// </summary>
    /// <remarks>
    /// If it is <c>false</c>, a graph with a node for each part of the lambda observes it instead. The graph is the reference the accelerated way is held against, and isn't meant for production.
    /// </remarks>
    public bool UseObservationAcceleration { get; set; } = isAccelerating;

    /// <summary>
    /// Has objects which a constructor made disposed of, which matters only if <see cref="DisposeConstructedObjects"/> is <c>false</c>
    /// </summary>
    /// <param name="type">The type</param>
    /// <param name="constructorParameterTypes">The types of the parameters of its constructor</param>
    /// <returns><c>true</c> if this is new, or <c>false</c> if it was there already or nothing it yields could ever be disposed of</returns>
    public bool AddConstructedTypeDisposal(Type type, params Type[] constructorParameterTypes)
    {
        ThrowIfNull(type, constructorParameterTypes);
        if (!MayBeDisposedOf(type) || IndexOf(type, constructorParameterTypes) >= 0)
            return false;
        constructors.Add((type, [.. constructorParameterTypes]));
        return true;
    }

    /// <summary>
    /// Has objects which a constructor made disposed of, which matters only if <see cref="DisposeConstructedObjects"/> is <c>false</c>
    /// </summary>
    /// <param name="constructor">The constructor</param>
    /// <returns><c>true</c> if this is new, or <c>false</c> if it was there already or nothing it yields could ever be disposed of</returns>
    public bool AddConstructedTypeDisposal(ConstructorInfo constructor) =>
        AddConstructedTypeDisposal(TypeOf(constructor), ParametersOf(constructor));

    /// <summary>
    /// Has what the body of a lambda yields disposed of, wherever an expression gets it in the same way
    /// </summary>
    /// <param name="lambda">A lambda whose body calls the constructor, method, operator or getter, such as <c>() =&gt; Portraits.Load("")</c></param>
    /// <returns><c>true</c> if this is new, or <c>false</c> if it was there already or nothing it yields could ever be disposed of</returns>
    /// <exception cref="NotSupportedException">The body of the lambda calls none of these</exception>
    public bool AddExpressionValueDisposal<T>(Expression<Func<T>> lambda) =>
        AddExpressionValueDisposal(lambda, false);

    /// <summary>
    /// Has what the body of a lambda yields disposed of, wherever an expression gets it in the same way
    /// </summary>
    /// <param name="lambda">A lambda whose body calls the constructor, method, operator or getter, such as <c>() =&gt; Portraits.Load("")</c></param>
    /// <param name="useGenericDefinition">Whether this goes for the generic method, whatever its type arguments</param>
    /// <returns><c>true</c> if this is new, or <c>false</c> if it was there already or nothing it yields could ever be disposed of</returns>
    /// <exception cref="ArgumentException"><paramref name="useGenericDefinition"/> is <c>true</c>, and what it calls isn't generic</exception>
    /// <exception cref="NotSupportedException">The body of the lambda calls none of these, or a constructor while <paramref name="useGenericDefinition"/> is <c>true</c></exception>
    public bool AddExpressionValueDisposal<T>(Expression<Func<T>> lambda, bool useGenericDefinition) =>
        CalledBy(lambda) switch
        {
            ConstructorInfo constructor when !useGenericDefinition => AddConstructedTypeDisposal(constructor),
            ConstructorInfo => throw new NotSupportedException($"{lambda} calls a constructor, which is never generic"),
            MethodInfo method => AddMethodReturnValueDisposal(method, useGenericDefinition),
            _ => throw NotSupported(lambda)
        };

    /// <summary>
    /// Has what a method returns disposed of
    /// </summary>
    /// <param name="method">The method, which may be named through a class which inherits or overrides it, and then goes for what it overrides, too, unless it returns a narrower type than that</param>
    /// <returns><c>true</c> if this is new, or <c>false</c> if it was there already or nothing it yields could ever be disposed of</returns>
    public bool AddMethodReturnValueDisposal(MethodInfo method) =>
        AddMethodReturnValueDisposal(method, false);

    /// <summary>
    /// Has what a method returns disposed of
    /// </summary>
    /// <param name="method">The method</param>
    /// <param name="useGenericDefinition">Whether this goes for the generic method, whatever its type arguments</param>
    /// <returns><c>true</c> if this is new, or <c>false</c> if it was there already or nothing it yields could ever be disposed of</returns>
    /// <exception cref="ArgumentException"><paramref name="useGenericDefinition"/> is <c>true</c>, and the method isn't generic</exception>
    public bool AddMethodReturnValueDisposal(MethodInfo method, bool useGenericDefinition)
    {
        ArgumentNullException.ThrowIfNull(method);
        if (useGenericDefinition && !method.IsGenericMethod)
            throw new ArgumentException("the method specified is not generic", nameof(useGenericDefinition));
        return MayBeDisposedOf(method.ReturnType) && methods.Add(useGenericDefinition ? method.GetGenericMethodDefinition() : method);
    }

    /// <summary>
    /// Has what a property yields disposed of
    /// </summary>
    /// <param name="property">The property</param>
    /// <returns><c>true</c> if this is new, or <c>false</c> if it was there already or nothing it yields could ever be disposed of</returns>
    /// <exception cref="ArgumentException">The property has no getter there, as where an override has only a setter</exception>
    public bool AddPropertyValueDisposal(PropertyInfo property) =>
        AddPropertyValueDisposal(property, false);

    /// <summary>
    /// Has what a property yields disposed of
    /// </summary>
    /// <param name="property">The property</param>
    /// <param name="useGenericDefinition">Must be <c>false</c>, since what reads a property is never generic</param>
    /// <returns><c>true</c> if this is new, or <c>false</c> if it was there already or nothing it yields could ever be disposed of</returns>
    /// <exception cref="ArgumentException"><paramref name="useGenericDefinition"/> is <c>true</c>, or the property has no getter there</exception>
    public bool AddPropertyValueDisposal(PropertyInfo property, bool useGenericDefinition) =>
        AddMethodReturnValueDisposal(GetterOf(property), useGenericDefinition);

    /// <summary>
    /// Whether objects which a constructor made are disposed of
    /// </summary>
    /// <param name="type">The type</param>
    /// <param name="constructorParameterTypes">The types of the parameters of its constructor</param>
    /// <returns><c>true</c> if it is to be disposed of</returns>
    public bool IsConstructedTypeDisposed(Type type, params Type[] constructorParameterTypes)
    {
        ThrowIfNull(type, constructorParameterTypes);
        return DisposeConstructedObjects || IndexOf(type, constructorParameterTypes) >= 0;
    }

    /// <summary>
    /// Whether objects which a constructor made are disposed of
    /// </summary>
    /// <param name="constructor">The constructor</param>
    /// <returns><c>true</c> if it is to be disposed of</returns>
    public bool IsConstructedTypeDisposed(ConstructorInfo constructor) =>
        IsConstructedTypeDisposed(TypeOf(constructor), ParametersOf(constructor));

    /// <summary>
    /// Whether what the body of a lambda yields is disposed of
    /// </summary>
    /// <param name="lambda">A lambda whose body calls the constructor, method, operator or getter, such as <c>() =&gt; Portraits.Load("")</c></param>
    /// <returns><c>true</c> if it is to be disposed of</returns>
    /// <exception cref="NotSupportedException">The body of the lambda calls none of these</exception>
    public bool IsExpressionValueDisposed<T>(Expression<Func<T>> lambda) =>
        CalledBy(lambda) switch
        {
            ConstructorInfo constructor => IsConstructedTypeDisposed(constructor),
            MethodInfo method => IsMethodReturnValueDisposed(method),
            _ => throw NotSupported(lambda)
        };

    /// <summary>
    /// Whether what a method returns is disposed of, because of these options or because it is marked with <see cref="DisposeWhenDiscardedAttribute"/>
    /// </summary>
    /// <param name="method">The method</param>
    /// <returns><c>true</c> if it is to be disposed of</returns>
    public bool IsMethodReturnValueDisposed(MethodInfo method)
    {
        ArgumentNullException.ThrowIfNull(method);
        return Declarations.Of(method).ReturnParameter.IsDefined(typeof(DisposeWhenDiscardedAttribute), true) || methods.Contains(method) || method.IsGenericMethod && methods.Contains(method.GetGenericMethodDefinition());
    }

    /// <summary>
    /// Whether what a property yields is disposed of, because of these options or because its getter is marked with <see cref="DisposeWhenDiscardedAttribute"/>
    /// </summary>
    /// <param name="property">The property</param>
    /// <returns><c>true</c> if it is to be disposed of</returns>
    /// <exception cref="ArgumentException">The property has no getter there, as where an override has only a setter</exception>
    public bool IsPropertyValueDisposed(PropertyInfo property) =>
        IsMethodReturnValueDisposed(GetterOf(property));

    /// <summary>
    /// Takes back that objects which a constructor made are disposed of
    /// </summary>
    /// <param name="type">The type</param>
    /// <param name="constructorParameterTypes">The types of the parameters of its constructor</param>
    /// <returns><c>true</c> if it was there, or <c>false</c> if not</returns>
    public bool RemoveConstructedTypeDisposal(Type type, params Type[] constructorParameterTypes)
    {
        ThrowIfNull(type, constructorParameterTypes);
        if (IndexOf(type, constructorParameterTypes) is not (>= 0 and var index))
            return false;
        constructors.RemoveAt(index);
        return true;
    }

    /// <summary>
    /// Takes back that objects which a constructor made are disposed of
    /// </summary>
    /// <param name="constructor">The constructor</param>
    /// <returns><c>true</c> if it was there, or <c>false</c> if not</returns>
    public bool RemoveConstructedTypeDisposal(ConstructorInfo constructor) =>
        RemoveConstructedTypeDisposal(TypeOf(constructor), ParametersOf(constructor));

    /// <summary>
    /// Takes back that what the body of a lambda yields is disposed of
    /// </summary>
    /// <param name="lambda">A lambda whose body calls the constructor, method, operator or getter, such as <c>() =&gt; Portraits.Load("")</c></param>
    /// <returns><c>true</c> if it was there, or <c>false</c> if not</returns>
    /// <exception cref="NotSupportedException">The body of the lambda calls none of these</exception>
    public bool RemoveExpressionValueDisposal<T>(Expression<Func<T>> lambda) =>
        CalledBy(lambda) switch
        {
            ConstructorInfo constructor => RemoveConstructedTypeDisposal(constructor),
            MethodInfo method => RemoveMethodReturnValueDisposal(method),
            _ => throw NotSupported(lambda)
        };

    /// <summary>
    /// Takes back that what a method returns is disposed of
    /// </summary>
    /// <param name="method">The method</param>
    /// <returns><c>true</c> if it was there, or <c>false</c> if not</returns>
    public bool RemoveMethodReturnValueDisposal(MethodInfo method)
    {
        ArgumentNullException.ThrowIfNull(method);
        return methods.Remove(method);
    }

    /// <summary>
    /// Takes back that what a property yields is disposed of
    /// </summary>
    /// <param name="property">The property</param>
    /// <returns><c>true</c> if it was there, or <c>false</c> if not</returns>
    /// <exception cref="ArgumentException">The property has no getter there, as where an override has only a setter</exception>
    public bool RemovePropertyValueDisposal(PropertyInfo property) =>
        RemoveMethodReturnValueDisposal(GetterOf(property));

    /// <summary>
    /// Whether what an expression makes or is handed there is to be disposed of
    /// </summary>
    internal bool IsDisposedOf(Expression node) =>
        node switch
        {
            ListInitExpression { NewExpression: var made } => IsDisposedOf(made),
            MemberInitExpression { NewExpression: var made } => IsDisposedOf(made),
            NewExpression { Constructor: var constructor } => IsDisposable(node.Type) && (constructor is null ? DisposeConstructedObjects : IsConstructedTypeDisposed(constructor)),
            _ => CalledBy(node) is MethodInfo method && IsMethodReturnValueDisposed(method)
        };

    static MethodBase? CalledBy(LambdaExpression lambda)
    {
        ArgumentNullException.ThrowIfNull(lambda);
        return CalledBy(lambda.Body);
    }

    static MethodBase? CalledBy(Expression node) =>
        node switch
        {
            BinaryExpression binary => binary.Method,
            IndexExpression index => index.Indexer?.GetMethod,
            MemberExpression { Member: PropertyInfo property } => property.GetMethod,
            MethodCallExpression call => call.Method,
            NewExpression made => made.Constructor,
            UnaryExpression unary => unary.Method,
            _ => null
        };

    static MethodInfo GetterOf(PropertyInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return property.GetMethod ?? throw new ArgumentException("the property specified does not have a getter", nameof(property));
    }

    int IndexOf(Type type, Type[] parameters) =>
        constructors.FindIndex(one => one.Type == type && one.Parameters.AsSpan().SequenceEqual(parameters));

    internal static bool IsDisposable(Type type) =>
        typeof(IDisposable).IsAssignableFrom(type) || typeof(IAsyncDisposable).IsAssignableFrom(type);

    static bool MayBeDisposedOf(Type type) =>
        !type.IsSealed || IsDisposable(type);

    static NotSupportedException NotSupported(LambdaExpression lambda) =>
        new($"{lambda} calls nothing whose value could be disposed of");

    static Type[] ParametersOf(ConstructorInfo constructor) =>
        Array.ConvertAll(constructor.GetParameters(), parameter => parameter.ParameterType);

    static void ThrowIfNull(Type type, Type[] parameters)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(parameters);
        if (Array.IndexOf(parameters, null) >= 0)
            throw new ArgumentException("One or more constructor parameter types are null", nameof(parameters));
    }

    static Type TypeOf(ConstructorInfo constructor)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        return constructor.DeclaringType ?? throw new ArgumentException("The constructor does not have a declaring type", nameof(constructor));
    }
}
