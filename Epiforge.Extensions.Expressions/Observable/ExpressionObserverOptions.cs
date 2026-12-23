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
    /// An object the observer is to dispose of, whether it constructed it or received it from a method or a property, is disposed of once no thread is changing, reading or handling a change of what this observer, or any other which reads what this one's observations and queries hold, observes. A handler which does not return therefore holds back what its own observer discards and what every observer that one reads discards, and so do threads which keep changing what any of them observe with no instant between at which none is, for as long as that goes on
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
    /// When this is <c>true</c>, a query made by <c>ObserveWhere</c>, <c>ObserveSelect</c> or <c>ObserveOrderBy</c> over a collection, under this library's own <c>ExpressionObserver</c>, listens to each element's own change notifications and evaluates its expression for the element which announced, where it would build an observation of each element. It does where <c>UseObservationAcceleration</c> is <c>true</c> and the expression can be observed by subscribing directly to what it reads; reads nothing but members of the element and subexpressions which read nothing of the element, which every element shares, apart from what an element reaches beyond itself, as below; holds nothing it constructed; reads a shared subexpression only where it always evaluates it; and reads nothing through the element which nothing announces a change to, such as a field. An ordering also needs elements of a reference type, and no more than 32 keys; a filter or a projection over elements of a value type also needs ones which do not implement <see cref="INotifyPropertyChanged"/>, and takes each occurrence of a value as an element of its own, whatever the values' equality. An element whose evaluation follows a reference to another object, or enters an operand evaluated only sometimes which reads more than the element, is given an observation of its own, and keeps it until it leaves the query; so is an element which is itself a collection or dictionary the expression watches, and one which arrives after a value which nothing announces a change to has changed while other elements share what was built with the older value. A query which cannot observe its elements itself builds an observation of each and writes a warning with the event ID <c>Epiforge_Extensions_Expressions_QueryNotObservingElementsDirectly</c> to <c>Logger</c>, where one is set, at the <c>Warning</c> level, to which the logger's own filtering applies, saying why; only the build which becomes the query kept and handed to anyone who asks for the same query over the same source writes it, so a query handed out again, or one built on another thread at the same moment and set aside, writes none. A query observing its elements itself does not always hold, announce or fault as one building an observation of each element would: an element must raise <c>PropertyChanged</c> with itself as the sender, or with none, to be heard; where a handler of a query's announcement throws as the query hears a change of an element, the observer's other queries and observations of that element are given the change as well, before the exception reaches whatever raised the change where the thread raising it holds no query's lock, and otherwise once it holds none, which is after the exception has reached whatever raised the change, as it is where the thread raised the change while doing what it had put off until it held none, except where the element raised the change with another object as the sender or with none, which they are then not given as a change of the element, though where another object is named as the sender, the observer's observations of that object and its queries holding that object as an element are evaluated again, and where an element's or a result's own equality, hash code or comparison raised the change as a query compared it, which they may then be given while that query's lock is held; where an element raises a change by calling its handlers one at a time and goes on past one which throws, those called after it may be given the change twice, which costs time but leaves nothing wrong; where an element's getter changes a different element while the query first reads it, the query announces that other element's change after the arrival, where a query building observations announces it before; and other differences are known. Where a query instead builds an observation of each element and its handler throws as it hears a change of an element, an observation the observer made of that element through its other kind of registration, such as one of a member of the element made by <c>Observe</c>, can be left without the change, as in 8.0; and on either way of observing elements, a change is given only within the observer whose query's handler threw, so a query or observation of another observer which the element would have told after that query can be left without it. A query is not reentrant: where a handler of an announcement changes an element or the source, an ordering, and where this is <c>true</c> a filter or a projection as well, takes that change once every handler has been told of the one under way, even where that handler is the only one, so what the handler reads of the query before then can be what it held before; an <see cref="ObservableCollection{T}"/> makes such a change at once where it has one handler, and otherwise throws, so do such work after the announcement. This is <c>false</c> by default, as in 8.0, and offered as a choice under the limits above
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
