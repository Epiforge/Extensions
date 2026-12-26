namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Defines the options available when instantiating a new <see cref="IExpressionObserver"/>
/// </summary>
/// <remarks>
/// An observer copies these options when it is instantiated, so a change made to them afterward, including one made through a method such as <see cref="AddIgnoredPropertyChangeNotification(PropertyInfo)"/>, reaches only observers instantiated after it
/// </remarks>
public class ExpressionObserverOptions
{
    internal static readonly ConcurrentDictionary<MethodInfo, MethodInfo> GenericMethodToGenericMethodDefinition = new();
    internal static readonly ConcurrentDictionary<MethodInfo, PropertyInfo?> PropertyGetMethodToProperty = new();
    internal static readonly ConcurrentDictionary<MethodInfo, bool> DisposeWhenDiscardedAttributeExistsByMethodInfo = [];

    internal static bool DisposeWhenDiscardedAttributeExistsByMethodInfoValueFactory(MethodInfo method) =>
        method.ReturnParameter.GetCustomAttributes(true).OfType<DisposeWhenDiscardedAttribute>().Any();

    internal static bool CannotBeDisposed(Type type) =>
        type.IsSealed && !IsDisposable(type);

    internal static bool IsDisposable(Type type) =>
        typeof(IDisposable).IsAssignableFrom(type) || typeof(IAsyncDisposable).IsAssignableFrom(type);

    internal static MethodInfo GetGenericMethodDefinitionFromGenericMethod(MethodInfo methodInfo) =>
        methodInfo.GetGenericMethodDefinition();

    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "A get method reaches here from the caller's expression; were its property trimmed away, the call is observed as the method call it is, which re-evaluates when its object changes rather than when the property announces")]
    internal static PropertyInfo? GetPropertyFromGetMethod(MethodInfo getMethod) =>
        getMethod.DeclaringType?.GetProperties().FirstOrDefault(property => property.GetMethod == getMethod);

    internal readonly ConcurrentDictionary<(Type type, EquatableList<Type> constuctorParameterTypes), byte> DisposeConstructedTypes = new();
    internal readonly ConcurrentDictionary<MethodInfo, byte> DisposeMethodReturnValues = new();
    internal readonly ConcurrentDictionary<PropertyInfo, byte> IgnoredPropertyChangeNotifications = new();

    /// <summary>
    /// Gets/sets whether the expression observer will block execution of the thread when it must asynchronously dispose of a previous value; the default is <c>false</c>
    /// </summary>
    public bool BlockOnAsyncDisposal { get; set; } = false;

    /// <summary>
    /// Gets/sets how many compiled lambdas the expression observer keeps for reuse when nothing observes them any longer; the default is <c>512</c>
    /// </summary>
    /// <remarks>
    /// Lambdas which differ only in the objects they captured are compiled once and share the result. So a line of code which makes a query takes no more room however often it runs, and keeping the result saves compiling it again the next time. Each one kept usually holds a few kilobytes, and more the longer the lambda is. Raise this if your app uses more different lambdas than this, and set it to zero to keep only those in use. A lambda which holds a quoted one or captures more than 64 objects is compiled each time, and one which refers to a type which can be unloaded is never kept
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The number is negative</exception>
    public int CompiledLambdasKept
    {
        get;
        set
        {
            if (value < 0)
                throw new ArgumentOutOfRangeException(nameof(value), value, "the number of compiled lambdas kept cannot be negative");
            field = value;
        }
    } = 512;

    /// <summary>
    /// Gets/sets whether the expression observer will subscribe to <see cref="INotifyCollectionChanged.CollectionChanged" /> events of constant expression values when present and cause re-evaluations when they occur; the default is <c>true</c>
    /// </summary>
    public bool ConstantExpressionsListenForCollectionChanged { get; set; } = true;

    /// <summary>
    /// Gets/sets whether the expression observer will subscribe to <see cref="INotifyDictionaryChanged.DictionaryChanged" /> events of constant expression values when present and cause re-evaluations when they occur; the default is <c>true</c>
    /// </summary>
    public bool ConstantExpressionsListenForDictionaryChanged { get; set; } = true;

    /// <summary>
    /// Gets/sets whether the expression observer will dispose of objects it has constructed when the objects are replaced or otherwise discarded; the default is <c>true</c>
    /// </summary>
    /// <remarks>
    /// An object the observer is to dispose of, whether it constructed it or received it from a method or a property, is disposed of once the observer has let go of it, and not while the thread which let go of it is in a handler of a change of a query or an observation. Disposal can come later, and other threads get no such protection
    /// </remarks>
    public bool DisposeConstructedObjects { get; set; } = true;

    /// <summary>
    /// Gets/sets whether the expression observer will dispose of objects it has received as a result of invoking static (Shared in Visual Basic) methods when the objects are replaced or otherwise discarded; the default is <c>true</c>
    /// </summary>
    /// <remarks>
    /// A disposable structure which a method was given and hands back, as it is or boxed, is the one structure, and is disposed of once. A structure has no identity of its own, though, so one a method keeps and hands out more than once, to two elements or to two observations, is taken for a new one each time and disposed of each time. Have such a method hand out a class instead, or set this to <c>false</c>
    /// </remarks>
    public bool DisposeStaticMethodReturnValues { get; set; } = true;

    /// <summary>
    /// Gets/sets whether observations may be built, changed and disposed of on more than one thread at a time; the default is <c>true</c>
    /// </summary>
    /// <remarks>
    /// Set this to <c>false</c> only when nothing an observer's observations read changes while another thread builds, evaluates or disposes of one of them, as when all of it happens on a user interface thread; the observer then evaluates without the interlocked operations which otherwise make it safe, and a change raised on another thread at the same time may be lost or evaluated against an observation half built, and observations disposed of on several threads at once may leave parts of themselves cached
    /// </remarks>
    public bool IsThreadSafe { get; set; } = true;

    /// <summary>
    /// Gets/sets the <see cref="ILogger"/> instance to which trace information will be written; the default is <c>null</c>
    /// </summary>
    public ILogger? Logger { get; set; }

    /// <summary>
    /// Gets/sets whether the expression observer will subscribe to <see cref="INotifyCollectionChanged.CollectionChanged" /> events of constant expression values when present and retrieved from a field of a compiler-generated type and cause re-evaluations when they occur; the default is <c>true</c>
    /// </summary>
    public bool MemberExpressionsListenToGeneratedTypesFieldValuesForCollectionChanged { get; set; } = true;

    /// <summary>
    /// Gets/sets whether the expression observer will subscribe to <see cref="INotifyDictionaryChanged.DictionaryChanged" /> events of constant expression values when present and retrieved from a field of a compiler-generated type and cause re-evaluations when they occur; the default is <c>true</c>
    /// </summary>
    public bool MemberExpressionsListenToGeneratedTypesFieldValuesForDictionaryChanged { get; set; } = true;

    /// <summary>
    /// Gets/sets whether a query which filters, projects or orders a collection observes its elements itself, without building an observation for each of them; the default is <c>false</c>
    /// </summary>
    /// <remarks>
    /// <para>When this is <c>true</c>, a query made by <c>ObserveWhere</c>, <c>ObserveSelect</c> or <c>ObserveOrderBy</c> over a collection, under this library's own <see cref="ExpressionObserver"/>, listens to its elements itself and evaluates its expression again for the one which changed, rather than building an observation of each. It does so only where <see cref="UseObservationAcceleration"/> is <c>true</c> as well</para>
    /// <para>A query which cannot builds an observation of each element, as it would were this <c>false</c>, and writes a warning to <see cref="Logger"/> with the event ID <c>Epiforge_Extensions_Expressions_QueryNotObservingElementsDirectly</c>, saying why. The usual reasons are a value the observer must dispose of made from something which can change, an indexer whose target can change, an ordering of values or by more than 32 keys, and elements of a value type which implements <see cref="INotifyPropertyChanged"/>. A query which can may still give some of its elements an observation of their own. The other operators build their observations as before, and write no warning</para>
    /// <para>Which queries and expressions observe directly, how often and when an expression is evaluated, and the order of announcements within a change and between queries may change in any release</para>
    /// <para>Both ways hold the same results once changes stop, provided that everything the expression reads announces its changes, that nothing it reads throws, and that no handler changes a collection as that collection announces a change. They do not always announce alike. The readme describes the differences</para>
    /// <para>An element must raise <see cref="INotifyPropertyChanged.PropertyChanged"/> with itself as the sender, or with none, for a query which listens to it itself to hear the change. So must an element which is itself a collection or a dictionary raise <c>CollectionChanged</c> and <c>DictionaryChanged</c>. One which wraps another object should raise that object's events as its own</para>
    /// <para>A change to an element which leaves what the query holds as it was takes longer with this on. In return, a plain query over many elements is quicker to build and lighter to hold. Leave it <c>false</c> where most changes leave the result as it was</para>
    /// <para>The default is <c>false</c>. From version 10, queries will always observe their elements directly, and this option will be removed</para>
    /// </remarks>
    public bool ObservesElementsDirectly { get; set; }

    /// <summary>
    /// Gets/sets the method that will be invoked during the observable expression creation process to optimize expressions (default is <c>null</c>)
    /// </summary>
    public Func<Expression, Expression>? Optimizer { get; set; }

    /// <summary>
    /// Gets/sets whether the expression observer will prefer asynchronous disposal over synchronous disposal when both interfaces are implemented; the default is <c>true</c>
    /// </summary>
    public bool PreferAsyncDisposal { get; set; } = true;

    /// <summary>
    /// Gets/sets whether the expression observer may observe an eligible expression by subscribing directly to its change sources instead of by building a graph of observable expressions; the default is <c>true</c>; kept for compatibility, it gets and sets <see cref="UseObservationAcceleration"/>
    /// </summary>
    [Obsolete("Use the UseObservationAcceleration property")]
    public bool UseDirectSubscription
    {
        get => UseObservationAcceleration;
        set => UseObservationAcceleration = value;
    }

    /// <summary>
    /// Gets/sets whether the expression observer may observe an eligible expression by subscribing directly to its change sources instead of by building a graph of observable expressions; the default is <c>true</c>
    /// </summary>
    /// <remarks>
    /// This governs observations of expressions, not how queries observe their elements, which <see cref="ObservesElementsDirectly"/> decides, though a query observes its elements itself only where this is <c>true</c> as well
    /// </remarks>
    public bool UseObservationAcceleration { get; set; } = true;

    /// <summary>
    /// Specifies that the expression observer will dispose of objects it has created of the specified type and using constructor arguments of the specified types when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="type">The type of object created</param>
    /// <param name="constuctorParameterTypes">The types of the arguments passed to the constructor, in order</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c>, which includes a type sealed and implementing neither disposal interface, since no value of it could ever be disposed</returns>
    public bool AddConstructedTypeDisposal(Type type, params Type[] constuctorParameterTypes)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(constuctorParameterTypes);
        if (constuctorParameterTypes.Any(constructorParameterType => constructorParameterType is null))
            throw new ArgumentException("One or more constructor parameter types are null", nameof(constuctorParameterTypes));
        if (CannotBeDisposed(type))
            return false;
        return DisposeConstructedTypes.TryAdd((type, new EquatableList<Type>(constuctorParameterTypes)), 1);
    }

    /// <summary>
    /// Specifies that the expression observer will dispose of objects they have created using the specified constructor when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="constructor">The constructor</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c>, which includes a declaring type sealed and implementing neither disposal interface, since no value of it could ever be disposed</returns>
    public bool AddConstructedTypeDisposal(ConstructorInfo constructor)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        if (constructor.DeclaringType is not { } declaringType)
            throw new ArgumentException("The constructor does not have a declaring type", nameof(constructor));
        if (CannotBeDisposed(declaringType))
            return false;
        return DisposeConstructedTypes.TryAdd((declaringType, new EquatableList<Type>([..constructor.GetParameters().Select(parameterInfo => parameterInfo.ParameterType)])), 1);
    }

    /// <summary>
    /// Specifies that the expression observer will dispose of objects it has received as a result of invoking a constructor, operator, or method, or getting the value of a property or indexer when the objects are replaced or otherwise discarded
    /// </summary>
    /// <typeparam name="T">The type of the objects</typeparam>
    /// <param name="lambda">An expression indicating the kind of behavior that is yielding the objects</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c></returns>
    public bool AddExpressionValueDisposal<T>(Expression<Func<T>> lambda) =>
        AddExpressionValueDisposal(lambda, false);

    /// <summary>
    /// Specifies that the expression observer will dispose of objects it has received as a result of invoking a constructor, operator, or method, or getting the value of a property or indexer when the objects are replaced or otherwise discarded
    /// </summary>
    /// <typeparam name="T">The type of the objects</typeparam>
    /// <param name="lambda">An expression indicating the kind of behavior that is yielding the objects</param>
    /// <param name="useGenericDefinition">Whether or not objects created by operators, methods, or property or indexer getters will be disposed regardless of generic type arguments used by the source</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c></returns>
    public bool AddExpressionValueDisposal<T>(Expression<Func<T>> lambda, bool useGenericDefinition)
    {
        ArgumentNullException.ThrowIfNull(lambda);
        return lambda.Body switch
        {
            BinaryExpression binary when binary.Method is { } method => AddMethodReturnValueDisposal(method, useGenericDefinition),
            IndexExpression index when index.Indexer is { } indexer => AddPropertyValueDisposal(indexer, useGenericDefinition),
            NewExpression @new when !useGenericDefinition && @new.Constructor is { } constructor => AddConstructedTypeDisposal(constructor),
            MemberExpression member when member.Member is PropertyInfo property => AddPropertyValueDisposal(property, useGenericDefinition),
            MethodCallExpression methodCallExpressionForPropertyGet when methodCallExpressionForPropertyGet.Method is { } method && PropertyGetMethodToProperty.GetOrAdd(method, GetPropertyFromGetMethod) is { } property => AddPropertyValueDisposal(property, useGenericDefinition),
            MethodCallExpression methodCall when methodCall.Method is { } method => AddMethodReturnValueDisposal(method, useGenericDefinition),
            UnaryExpression unary when unary.Method is { } method => AddMethodReturnValueDisposal(method, useGenericDefinition),
            _ => throw new NotSupportedException($"lambda expression body type {lambda.Body.GetType().Name} is not supported"),
        };
    }

    /// <summary>
    /// Specifies that property change notifications for the specified property will be ignored
    /// </summary>
    /// <remarks>
    /// An ignored property is treated as a static property is: it is read once and kept, and read again when what it is read through moves to another object. When it is read again is not specified, and it may differ between an observation evaluated directly and one evaluated by a graph, which can only matter for a value which changed without its change being followed
    /// </remarks>
    /// <param name="property">The property for which property change notifications will be ignored</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c></returns>
    public bool AddIgnoredPropertyChangeNotification(PropertyInfo property) =>
        IgnoredPropertyChangeNotifications.TryAdd(property, 1);

    /// <summary>
    /// Specifies that the expression observer will dispose of objects they have received as a result of invoking a specified method when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="method">The method yielding the objects</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c></returns>
    public bool AddMethodReturnValueDisposal(MethodInfo method) =>
        AddMethodReturnValueDisposal(method, false);

    /// <summary>
    /// Specifies that the expression observer will dispose of objects they have received as a result of invoking a specified method when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="method">The method yielding the objects</param>
    /// <param name="useGenericDefinition">Whether or not objects created by the method will be disposed regardless of generic type arguments used to make the method</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c>, which includes a return type sealed and implementing neither disposal interface, since no value of it could ever be disposed</returns>
    public bool AddMethodReturnValueDisposal(MethodInfo method, bool useGenericDefinition)
    {
        ArgumentNullException.ThrowIfNull(method);
        if (useGenericDefinition)
        {
            if (!method.IsGenericMethod)
                throw new ArgumentException("the method specified is not generic", nameof(useGenericDefinition));
            method = GenericMethodToGenericMethodDefinition.GetOrAdd(method, GetGenericMethodDefinitionFromGenericMethod);
        }
        if (CannotBeDisposed(method.ReturnType))
            return false;
        return DisposeMethodReturnValues.TryAdd(method, 1);
    }

    /// <summary>
    /// Specifies that the expression observer will dispose of objects they have received as a result of getting the value of a specified property when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="property">The property yielding the objects</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c></returns>
    public bool AddPropertyValueDisposal(PropertyInfo property) =>
        AddPropertyValueDisposal(property, false);

    /// <summary>
    /// Specifies that the expression observer will dispose of objects they have received as a result of getting the value of a specified property when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="property">The property yielding the objects</param>
    /// <param name="useGenericDefinition">Whether or not objects created by the property getter will be disposed regardless of generic type arguments used to make the property getter</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c>, which includes a property type sealed and implementing neither disposal interface, since no value of it could ever be disposed</returns>
    public bool AddPropertyValueDisposal(PropertyInfo property, bool useGenericDefinition)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (property.GetMethod is not { } getMethod)
            throw new ArgumentException("the property specified does not have a getter", nameof(property));
        return AddMethodReturnValueDisposal(getMethod, useGenericDefinition);
    }

    /// <summary>
    /// Gets whether the expression observer will dispose of objects they have created of the specified type and using constructor arguments of the specified types when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="type">The type of object created</param>
    /// <param name="constructorParameterTypes">The types of the arguments passed to the constructor, in order</param>
    /// <returns><c>true</c> if objects from this source will be disposed; otherwise, <c>false</c></returns>
    public bool IsConstructedTypeDisposed(Type type, params Type[] constructorParameterTypes) =>
        DisposeConstructedObjects || DisposeConstructedTypes.ContainsKey((type, new EquatableList<Type>(constructorParameterTypes)));

    /// <summary>
    /// Gets whether the expression observer will dispose of objects they have created using the specified constructor when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="constructor">The constructor</param>
    /// <returns><c>true</c> if objects from this source will be disposed; otherwise, <c>false</c></returns>
    public bool IsConstructedTypeDisposed(ConstructorInfo constructor)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        if (constructor.DeclaringType is not { } declaringType)
            throw new ArgumentException("the constructor specified does not have a declaring type", nameof(constructor));
        return DisposeConstructedTypes.ContainsKey((declaringType, new EquatableList<Type>([..constructor.GetParameters().Select(parameterInfo => parameterInfo.ParameterType)])));
    }

    /// <summary>
    /// Gets whether the expression observer will dispose of objects they have received as a result of invoking a constructor, operator, or method, or getting the value of a property or indexer when the objects are replaced or otherwise discarded
    /// </summary>
    /// <typeparam name="T">The type of the objects</typeparam>
    /// <param name="lambda">An expression indicating the kind of behavior that is yielding the objects</param>
    /// <returns><c>true</c> if objects from this source will be disposed; otherwise, <c>false</c></returns>
    public bool IsExpressionValueDisposed<T>(Expression<Func<T>> lambda)
    {
        ArgumentNullException.ThrowIfNull(lambda);
        return lambda.Body switch
        {
            BinaryExpression binary when binary.Method is { } method => IsMethodReturnValueDisposed(method),
            IndexExpression index when index.Indexer is { } indexer => IsPropertyValueDisposed(indexer),
            NewExpression @new when @new.Constructor is { } constructor => IsConstructedTypeDisposed(constructor),
            MemberExpression member when member.Member is PropertyInfo property => IsPropertyValueDisposed(property),
            MethodCallExpression methodCallExpressionForPropertyGet when methodCallExpressionForPropertyGet.Method is { } method && PropertyGetMethodToProperty.GetOrAdd(method, GetPropertyFromGetMethod) is { } property => IsPropertyValueDisposed(property),
            MethodCallExpression methodCall when methodCall.Method is { } method => IsMethodReturnValueDisposed(method),
            UnaryExpression unary when unary.Method is { } method => IsMethodReturnValueDisposed(method),
            _ => throw new NotSupportedException($"lambda expression body type {lambda.Body.GetType().Name} is not supported"),
        };
    }

    /// <summary>
    /// Gets whether the expression observer will ignore property change notifications for the specified property
    /// </summary>
    /// <param name="property">The property</param>
    /// <returns><c>true</c> if property change notifications for this property will be ignored; otherwise, <c>false</c></returns>
    public bool IsIgnoredPropertyChangeNotification(PropertyInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);
        return IgnoredPropertyChangeNotifications.ContainsKey(property);
    }

    /// <summary>
    /// Gets whether the expression observer will dispose of objects they have received as a result of invoking a specified method when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="method">The method yielding the objects</param>
    /// <returns><c>true</c> if objects from this source will be disposed; otherwise, <c>false</c></returns>
    public bool IsMethodReturnValueDisposed(MethodInfo method)
    {
        ArgumentNullException.ThrowIfNull(method);
        return method.IsStatic && DisposeStaticMethodReturnValues || DisposeMethodReturnValues.ContainsKey(method) || method.IsGenericMethod && DisposeMethodReturnValues.ContainsKey(GenericMethodToGenericMethodDefinition.GetOrAdd(method, GetGenericMethodDefinitionFromGenericMethod)) || DisposeWhenDiscardedAttributeExistsByMethodInfo.GetOrAdd(method, DisposeWhenDiscardedAttributeExistsByMethodInfoValueFactory);
    }

    /// <summary>
    /// Gets whether the expression observer will dispose of objects they have received as a result of getting the value of a specified property when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="property">The property yielding the objects</param>
    /// <returns><c>true</c> if objects from this source will be disposed; otherwise, <c>false</c></returns>
    public bool IsPropertyValueDisposed(PropertyInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (property.GetMethod is not { } getMethod)
            throw new ArgumentException("the property specified does not have a getter", nameof(property));
        return IsMethodReturnValueDisposed(getMethod);
    }

    /// <summary>
    /// Specifies that the expression observer will not dispose of objects they have created of the specified type and using constructor arguments of the specified types when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="type">The type of object created</param>
    /// <param name="constuctorParameterTypes">The types of the arguments passed to the constructor, in order</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c></returns>
    public bool RemoveConstructedTypeDisposal(Type type, params Type[] constuctorParameterTypes) =>
        DisposeConstructedTypes.TryRemove((type, new EquatableList<Type>(constuctorParameterTypes)), out _);

    /// <summary>
    /// Specifies that the expression observer will not dispose of objects they have created using the specified constructor when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="constructor">The constructor</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c></returns>
    public bool RemoveConstructedTypeDisposal(ConstructorInfo constructor)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        if (constructor.DeclaringType is not { } declaringType)
            throw new ArgumentException("the constructor specified does not have a declaring type", nameof(constructor));
        return DisposeConstructedTypes.TryRemove((declaringType, new EquatableList<Type>([..constructor.GetParameters().Select(parameterInfo => parameterInfo.ParameterType)])), out _);
    }

    /// <summary>
    /// Specifies that the expression observer will not dispose of objects they have received as a result of invoking a constructor, operator, or method, or getting the value of a property or indexer when the objects are replaced or otherwise discarded
    /// </summary>
    /// <typeparam name="T">The type of the objects</typeparam>
    /// <param name="lambda">An expression indicating the kind of behavior that is yielding the objects</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c></returns>
    public bool RemoveExpressionValueDisposal<T>(Expression<Func<T>> lambda)
    {
        ArgumentNullException.ThrowIfNull(lambda);
        return lambda.Body switch
        {
            BinaryExpression binary when binary.Method is { } method => RemoveMethodReturnValueDisposal(method),
            IndexExpression index when index.Indexer is { } indexer => RemovePropertyValueDisposal(indexer),
            NewExpression @new when @new.Constructor is { } constructor => RemoveConstructedTypeDisposal(constructor),
            MemberExpression member when member.Member is PropertyInfo property => RemovePropertyValueDisposal(property),
            MethodCallExpression methodCallExpressionForPropertyGet when methodCallExpressionForPropertyGet.Method is { } method && PropertyGetMethodToProperty.GetOrAdd(method, GetPropertyFromGetMethod) is { } property => RemovePropertyValueDisposal(property),
            MethodCallExpression methodCall when methodCall.Method is { } method => RemoveMethodReturnValueDisposal(method),
            UnaryExpression unary when unary.Method is { } method => RemoveMethodReturnValueDisposal(method),
            _ => throw new NotSupportedException($"lambda expression body type {lambda.Body.GetType().Name} is not supported"),
        };
    }

    /// <summary>
    /// Specifies that the expression observer will not ignore property change notifications for the specified property
    /// </summary>
    /// <param name="property">The property</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c></returns>
    public bool RemoveIgnoredPropertyChangeNotification(PropertyInfo property) =>
        IgnoredPropertyChangeNotifications.TryRemove(property, out _);

    /// <summary>
    /// Specifies that the expression observer will not dispose of objects they have received as a result of invoking a specified method when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="method">The method yielding the objects</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c></returns>
    public bool RemoveMethodReturnValueDisposal(MethodInfo method) =>
        DisposeMethodReturnValues.TryRemove(method, out _);

    /// <summary>
    /// Specifies that active expressions using these options will not dispose of objects they have received as a result of getting the value of a specified property when the objects are replaced or otherwise discarded
    /// </summary>
    /// <param name="property">The property yielding the objects</param>
    /// <returns><c>true</c> if this has resulted in a change in the options; otherwise, <c>false</c></returns>
    public bool RemovePropertyValueDisposal(PropertyInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (property.GetMethod is not { } getMethod)
            throw new ArgumentException("the property specified does not have a getter", nameof(property));
        return RemoveMethodReturnValueDisposal(getMethod);
    }
}
