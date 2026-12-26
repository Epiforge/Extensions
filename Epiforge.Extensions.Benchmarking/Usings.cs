global using BenchmarkDotNet.Attributes;
global using BenchmarkDotNet.Configs;
global using BenchmarkDotNet.Filters;
global using BenchmarkDotNet.Jobs;
global using BenchmarkDotNet.Running;
global using BenchmarkDotNet.Toolchains.NativeAot;
global using Epiforge.Extensions.Blazor;
global using Epiforge.Extensions.Collections.Generic;
global using Epiforge.Extensions.Collections.ObjectModel;
global using Epiforge.Extensions.Collections.Specialized;
global using Epiforge.Extensions.Components;
global using Epiforge.Extensions.Components.Threading;
global using Epiforge.Extensions.Expressions;
global using Epiforge.Extensions.Expressions.Observable;
global using Epiforge.Extensions.Expressions.Observable.Query;
global using Microsoft.AspNetCore.Components;
global using Microsoft.AspNetCore.Components.RenderTree;
global using Microsoft.AspNetCore.Components.Rendering;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Logging.Abstractions;
#if !RELEASED_EXPRESSIONS
global using Microsoft.VisualStudio.TestTools.UnitTesting;
#endif
global using Nito.AsyncEx;
#if !RELEASED_EXPRESSIONS
global using NSubstitute;
#endif
global using Perfolizer.Horology;
#if IS_NET_8_0_OR_GREATER
global using System.Collections.Frozen;
#endif
global using System.Collections;
global using System.Collections.Concurrent;
global using System.Collections.Immutable;
global using System.Collections.ObjectModel;
global using System.Collections.Specialized;
global using System.ComponentModel;
global using System.Diagnostics;
global using System.Diagnostics.CodeAnalysis;
global using System.Dynamic;
global using System.Globalization;
global using System.Linq.Expressions;
global using System.Reflection;
global using System.Runtime.CompilerServices;
global using System.Runtime.ExceptionServices;
global using System.Runtime.InteropServices;
global using System.Text;
global using IComponent = Microsoft.AspNetCore.Components.IComponent;
#if !RELEASED_EXPRESSIONS
global using SoakAttribute = Epiforge.Extensions.Benchmarking.SoakAttribute;
#endif
global using ThreadState = System.Threading.ThreadState;
