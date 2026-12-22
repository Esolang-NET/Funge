using Microsoft.CodeAnalysis.CSharp;
using System.Text;

namespace Esolang.Funge.Generator;

partial class MethodGenerator
{

    [Flags]
    enum RuntimeFacadeFeatures
    {
        None = 0,
        RunSync = 1 << 0,
        RunString = 1 << 1,
        RunEnumerable = 1 << 2,
        RunAsyncEnumerable = 1 << 3,
        RunTask = 1 << 4,
        RunTaskInt = 1 << 5,
        RunTaskString = 1 << 6,
        RunValueTask = 1 << 7,
        RunValueTaskInt = 1 << 8,
        RunValueTaskString = 1 << 9,
        RunWithLogging = 1 << 10,
        FingerprintSupport = 1 << 11,
    }

    static void EmitRuntimeIfNeeded(StringBuilder builder, RuntimeFacadeFeatures features, KnownFungeTypes fungeTypes, LanguageVersion languageVersion)
    {
        if (features == RuntimeFacadeFeatures.None) return;
        BuildRuntimeSource(builder, features, fungeTypes, languageVersion);
    }

    static string BuildRuntimeFacadeMethods(RuntimeFacadeFeatures features)
    {
        var runWithLogging = (features & RuntimeFacadeFeatures.RunWithLogging) != 0;
        var fingerprintSupport = (features & RuntimeFacadeFeatures.FingerprintSupport) != 0;
        var loggingArgument = runWithLogging ? ", object? logger = null" : "";
        var withLoggingArgument = runWithLogging ? ", logger: logger" : "";
        var fingerprintArgument = fingerprintSupport ? $$"""
        , {{Names.IEnumerable}}<{{Names.IFingerprint}}>? fingerprints = null
        """ : "";
        var withFingerprintArgument = fingerprintSupport ? ", fingerprints: fingerprints" : "";
        var sb = new StringBuilder();
        if ((features & RuntimeFacadeFeatures.RunSync) != 0)
            sb.Append($$"""
                [{{Names.EditorBrowsable}}({{Names.EditorBrowsableState}}.Never)]
                {{GeneratedCodeAttributeSource}}
                internal static int RunSync({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, {{Names.TextWriter}} output, bool hasInput, bool hasOutput, {{Names.CancellationToken}} ct = default, {{Names.IEnumerable}}<string>? args = null, {{Names.IEnumerable}}<string>? envs = null{{loggingArgument}}{{fingerprintArgument}})
                    => RunCore(cells, minX, minY, minZ, maxX, maxY, maxZ, input, output, hasInput, hasOutput, ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}});
        """);
        if ((features & RuntimeFacadeFeatures.RunString) != 0)
            sb.Append($$"""
                [{{Names.EditorBrowsable}}({{Names.EditorBrowsableState}}.Never)]
                {{GeneratedCodeAttributeSource}}
                internal static string RunString({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, bool hasInput, bool hasOutput, {{Names.CancellationToken}} ct = default, {{Names.IEnumerable}}<string>? args = null, {{Names.IEnumerable}}<string>? envs = null{{loggingArgument}}{{fingerprintArgument}})
                {
                    using var output = new {{Names.StringWriter}}();
                    RunCore(cells, minX, minY, minZ, maxX, maxY, maxZ, input, output, hasInput, hasOutput, ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}});
                    return output.ToString();
                }
        """);
        if ((features & RuntimeFacadeFeatures.RunEnumerable) != 0)
            sb.Append($$"""
                [{{Names.EditorBrowsable}}({{Names.EditorBrowsableState}}.Never)]
                {{GeneratedCodeAttributeSource}}
                internal static {{Names.IEnumerable}}<byte> RunEnumerable({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, bool hasInput, bool hasOutput, {{Names.CancellationToken}} ct = default, {{Names.IEnumerable}}<string>? args = null, {{Names.IEnumerable}}<string>? envs = null{{loggingArgument}}{{fingerprintArgument}})
                {
                    foreach (var b in RunCoreEnumerable(cells, minX, minY, minZ, maxX, maxY, maxZ, input, hasInput, hasOutput, ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}}))
                        yield return b;
                }
        """);
        if ((features & RuntimeFacadeFeatures.RunAsyncEnumerable) != 0)
            sb.Append($$"""
                [{{Names.EditorBrowsable}}({{Names.EditorBrowsableState}}.Never)]
                {{GeneratedCodeAttributeSource}}
                internal static async {{Names.IAsyncEnumerable}}<byte> RunAsyncEnumerable({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, bool hasInput, bool hasOutput, [{{Names.EnumeratorCancellation}}] {{Names.CancellationToken}} ct = default, {{Names.IEnumerable}}<string>? args = null, {{Names.IEnumerable}}<string>? envs = null{{loggingArgument}}{{fingerprintArgument}})
                {
                    await foreach (var b in RunCoreAsyncEnumerable(cells, minX, minY, minZ, maxX, maxY, maxZ, input, hasInput, hasOutput, ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}}))
                        yield return b;
                }
        """);
        if ((features & RuntimeFacadeFeatures.RunTask) != 0)
            sb.Append($$"""
                [{{Names.EditorBrowsable}}({{Names.EditorBrowsableState}}.Never)]
                {{GeneratedCodeAttributeSource}}
                internal static {{Names.Task}} RunTask({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, {{Names.TextWriter}} output, bool hasInput, bool hasOutput, {{Names.CancellationToken}} ct = default, {{Names.IEnumerable}}<string>? args = null, {{Names.IEnumerable}}<string>? envs = null{{loggingArgument}}{{fingerprintArgument}})
                    => {{Names.Task}}.Run(() => RunCore(cells, minX, minY, minZ, maxX, maxY, maxZ, input, output, hasInput, hasOutput, ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}}), ct);
        """);
        if ((features & RuntimeFacadeFeatures.RunTaskInt) != 0)
            sb.Append($$"""
                [{{Names.EditorBrowsable}}({{Names.EditorBrowsableState}}.Never)]
                {{GeneratedCodeAttributeSource}}
                internal static {{Names.Task}}<int> RunTaskInt({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, {{Names.TextWriter}} output, bool hasInput, bool hasOutput, {{Names.CancellationToken}} ct = default, {{Names.IEnumerable}}<string>? args = null, {{Names.IEnumerable}}<string>? envs = null{{loggingArgument}}{{fingerprintArgument}})
                    => {{Names.Task}}.Run(() => RunCore(cells, minX, minY, minZ, maxX, maxY, maxZ, input, output, hasInput, hasOutput, ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}}), ct);
        """);
        if ((features & RuntimeFacadeFeatures.RunTaskString) != 0)
            sb.Append($$"""
                [{{Names.EditorBrowsable}}({{Names.EditorBrowsableState}}.Never)]
                {{GeneratedCodeAttributeSource}}
                internal static {{Names.Task}}<string> RunTaskString({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, bool hasInput, bool hasOutput, {{Names.CancellationToken}} ct = default, {{Names.IEnumerable}}<string>? args = null, {{Names.IEnumerable}}<string>? envs = null{{loggingArgument}}{{fingerprintArgument}})
                {
                    return {{Names.Task}}.Run(() =>
                    {
                        using var output = new {{Names.StringWriter}}();
                        RunCore(cells, minX, minY, minZ, maxX, maxY, maxZ, input, output, hasInput, hasOutput, ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}});
                        return output.ToString();
                    }, ct);
                }
        """);
        if ((features & RuntimeFacadeFeatures.RunValueTask) != 0)
            sb.Append($$"""
                [{{Names.EditorBrowsable}}({{Names.EditorBrowsableState}}.Never)]
                {{GeneratedCodeAttributeSource}}
                internal static {{Names.ValueTask}} RunValueTask({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, {{Names.TextWriter}} output, bool hasInput, bool hasOutput, {{Names.CancellationToken}} ct = default, {{Names.IEnumerable}}<string>? args = null, {{Names.IEnumerable}}<string>? envs = null{{loggingArgument}}{{fingerprintArgument}})
                    => new({{Names.Task}}.Run(() => RunCore(cells, minX, minY, minZ, maxX, maxY, maxZ, input, output, hasInput, hasOutput, ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}}), ct));
        """);
        if ((features & RuntimeFacadeFeatures.RunValueTaskInt) != 0)
            sb.Append($$"""
                [{{Names.EditorBrowsable}}({{Names.EditorBrowsableState}}.Never)]
                {{GeneratedCodeAttributeSource}}
                internal static {{Names.ValueTask}}<int> RunValueTaskInt({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, {{Names.TextWriter}} output, bool hasInput, bool hasOutput, {{Names.CancellationToken}} ct = default, {{Names.IEnumerable}}<string>? args = null, {{Names.IEnumerable}}<string>? envs = null{{loggingArgument}}{{fingerprintArgument}})
                    => new({{Names.Task}}.Run(() => RunCore(cells, minX, minY, minZ, maxX, maxY, maxZ, input, output, hasInput, hasOutput, ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}}), ct));
        """);
        if ((features & RuntimeFacadeFeatures.RunValueTaskString) != 0)
            sb.Append($$"""
                [{{Names.EditorBrowsable}}({{Names.EditorBrowsableState}}.Never)]
                {{GeneratedCodeAttributeSource}}
                internal static {{Names.ValueTask}}<string> RunValueTaskString({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, bool hasInput, bool hasOutput, {{Names.CancellationToken}} ct = default, {{Names.IEnumerable}}<string>? args = null, {{Names.IEnumerable}}<string>? envs = null{{loggingArgument}}{{fingerprintArgument}})
                {
                    return new {{Names.ValueTask}}<string>({{Names.Task}}.Run(() =>
                    {
                        using var output = new {{Names.StringWriter}}();
                        RunCore(cells, minX, minY, minZ, maxX, maxY, maxZ, input, output, hasInput, hasOutput, ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}});
                        return output.ToString();
                    }, ct));
                }
        """);
        return sb.ToString();
    }

    static string BuildInterfaceList(params string?[] interfaceNames)
    {
        var names = interfaceNames.Where(static name => !string.IsNullOrWhiteSpace(name)).ToArray();
        return " : " + string.Join(",\n                      ", names);
    }

    static string BuildImplementedInterfaceSuffix(params string?[] interfaceNames)
    {
        var names = interfaceNames.Where(static name => !string.IsNullOrWhiteSpace(name)).ToArray();
        if (names.Length == 0)
            return string.Empty;

        var sb = new StringBuilder();
        for (var i = 0; i < names.Length; i++)
            sb.AppendLine(",").Append("                      ").Append(names[i]);
        return sb.ToString();
    }

    static void BuildRuntimeSource(StringBuilder sb, RuntimeFacadeFeatures features, KnownFungeTypes fungeTypes, LanguageVersion languageVersion)
    {
        var runWithLogging = (features & RuntimeFacadeFeatures.RunWithLogging) != 0;
        var fingerprintSupport = (features & RuntimeFacadeFeatures.FingerprintSupport) != 0;
        // "internal" or "file"
        var toplevelModifiers = languageVersion is <= LanguageVersion.Default or >= LanguageVersion.CSharp10 ? "file" : "internal";
        var loggingArgument = runWithLogging ? ", object? logger = null" : "";
        var withLoggingArgument = runWithLogging ? ", logger: logger" : "";
        var fingerprintArgument = fingerprintSupport
            ? $$"""
            , {{Names.IEnumerable}}<{{Names.IFingerprint}}>? fingerprints = null
            """
            : "";
        var withFingerprintArgument = fingerprintSupport ? ", fingerprints: fingerprints" : "";
        var loggingCasts = runWithLogging ? $$"""
                    var __logger = logger as {{Names.ILogger}};
        """ : "";

        var logInstructionCall = runWithLogging ? """
                        Log.LogInstruction(__logger, ip.Id, (char)cell, ip.Position.X, ip.Position.Y, ip.Position.Z);
        """ : "";

        var logMessages = runWithLogging ? $$"""
                {{GeneratedCodeAttributeSource}}
                private static class Log
                {
                    private static readonly {{Names.Action}}<{{Names.ILogger}}, int, char, int, int, int, {{Names.Exception}}?> _instructionExecuted =
                        {{Names.LoggerMessage}}.Define<int, char, int, int, int>(
                            {{Names.LogLevel}}.Trace,
                            new {{Names.EventId}}(1, "InstructionExecuted"),
                            "IP {Id}: '{Instruction}' at ({X}, {Y}, {Z})");

                    [{{Names.MethodImpl}}({{Names.MethodImplOptions}}.AggressiveInlining)]
                    public static void LogInstruction({{Names.ILogger}}? logger, int id, char instruction, int x, int y, int z)
                    {
                        if (logger != null && logger.IsEnabled({{Names.LogLevel}}.Trace))
                        {
                            _instructionExecuted(logger, id, instruction, x, y, z, null);
                        }
                    }

                    private static readonly {{Names.Action}}<{{Names.ILogger}}, int, string, {{Names.Exception}}?> _fingerprintLoaded =
                        {{Names.LoggerMessage}}.Define<int, string>(
                            {{Names.LogLevel}}.Debug,
                            new {{Names.EventId}}(2, "FingerprintLoaded"),
                            "IP {Id}: Fingerprint '{Fingerprint}' loaded");

                    [{{Names.MethodImpl}}({{Names.MethodImplOptions}}.AggressiveInlining)]
                    public static void LogFingerprintLoaded({{Names.ILogger}}? logger, int id, string fingerprint)
                    {
                        if (logger != null && logger.IsEnabled({{Names.LogLevel}}.Debug))
                        {
                            _fingerprintLoaded(logger, id, fingerprint, null);
                        }
                    }

                    private static readonly {{Names.Action}}<{{Names.ILogger}}, int, string, {{Names.Exception}}?> _fingerprintUnloaded =
                        {{Names.LoggerMessage}}.Define<int, string>(
                            {{Names.LogLevel}}.Debug,
                            new {{Names.EventId}}(3, "FingerprintUnloaded"),
                            "IP {Id}: Fingerprint '{Fingerprint}' unloaded");

                    [{{Names.MethodImpl}}({{Names.MethodImplOptions}}.AggressiveInlining)]
                    public static void LogFingerprintUnloaded({{Names.ILogger}}? logger, int id, string fingerprint)
                    {
                        if (logger != null && logger.IsEnabled({{Names.LogLevel}}.Debug))
                        {
                            _fingerprintUnloaded(logger, id, fingerprint, null);
                        }
                    }

                    private static readonly {{Names.Action}}<{{Names.ILogger}}, int, int, {{Names.Exception}}?> _sysInfoRequested =
                        {{Names.LoggerMessage}}.Define<int, int>(
                            {{Names.LogLevel}}.Debug,
                            new {{Names.EventId}}(4, "SysInfoRequested"),
                            "IP {Id}: System information requested (Argument: {Value})");

                    [{{Names.MethodImpl}}({{Names.MethodImplOptions}}.AggressiveInlining)]
                    public static void LogSysInfoRequested({{Names.ILogger}}? logger, int id, int value)
                    {
                        if (logger != null && logger.IsEnabled({{Names.LogLevel}}.Debug))
                        {
                            _sysInfoRequested(logger, id, value, null);
                        }
                    }
                }
        """ : "";

        var runtimeExecutionContextInterfaces = BuildInterfaceList(
            Names.IFungeExecutionContext,
            fungeTypes.IFungeInstructionPointerContext is not null ? "global::Esolang.Funge.IFungeInstructionPointerContext" : null,
            fungeTypes.IFungeStackContext is not null ? "global::Esolang.Funge.IFungeStackContext" : null,
            fungeTypes.IFungeVectorContext is not null ? "global::Esolang.Funge.IFungeVectorContext" : null,
            fungeTypes.IFungeSpaceContext is not null ? "global::Esolang.Funge.IFungeSpaceContext" : null,
            fungeTypes.IFungeStorageOffsetContext is not null ? "global::Esolang.Funge.IFungeStorageOffsetContext" : null,
            fungeTypes.IFungeRandomContext is not null ? "global::Esolang.Funge.IFungeRandomContext" : null,
            fungeTypes.IFungePositionContext is not null ? "global::Esolang.Funge.IFungePositionContext" : null,
            fungeTypes.IFungeSemanticsContext is not null ? "global::Esolang.Funge.IFungeSemanticsContext" : null,
            fungeTypes.IFungeModeContext is not null ? "global::Esolang.Funge.IFungeModeContext" : null);
        // The cancellable interfaces extend the plain ones, so a
        // runtime context implements the cancellable form whenever
        // the referenced Abstractions declares it, and the plain
        // form otherwise; the token-taking methods are emitted
        // either way and simply are not interface implementations
        // against an older Abstractions.
        var runtimeInputContextSuffix = BuildImplementedInterfaceSuffix(
            fungeTypes.IFungeCancellableInputContext is not null
                ? "global::Esolang.Funge.IFungeCancellableInputContext"
                : fungeTypes.IFungeInputContext is not null ? "global::Esolang.Funge.IFungeInputContext" : null);
        var runtimeOutputContextSuffix = BuildImplementedInterfaceSuffix(
            fungeTypes.IFungeCancellableOutputContext is not null
                ? "global::Esolang.Funge.IFungeCancellableOutputContext"
                : fungeTypes.IFungeOutputContext is not null ? "global::Esolang.Funge.IFungeOutputContext" : null);
        var runtimeIoContextSuffix = BuildImplementedInterfaceSuffix(
            fungeTypes.IFungeCancellableInputContext is not null
                ? "global::Esolang.Funge.IFungeCancellableInputContext"
                : fungeTypes.IFungeInputContext is not null ? "global::Esolang.Funge.IFungeInputContext" : null,
            fungeTypes.IFungeCancellableOutputContext is not null
                ? "global::Esolang.Funge.IFungeCancellableOutputContext"
                : fungeTypes.IFungeOutputContext is not null ? "global::Esolang.Funge.IFungeOutputContext" : null);
        var lifecycleHelpers = fingerprintSupport && fungeTypes.IFungeInstructionPointerLifecycle is not null ? $$"""
                    {{GeneratedCodeAttributeSource}}
                    void NotifyInstructionPointerCloned(int parentInstructionPointerId, int childInstructionPointerId)
                    {
                        foreach (var __fingerprint in __fingerprintMap.Values)
                            if (__fingerprint is {{Names.IFungeInstructionPointerLifecycle}} __lifecycle)
                                __lifecycle.OnInstructionPointerCloned(parentInstructionPointerId, childInstructionPointerId);
                    }

                    {{GeneratedCodeAttributeSource}}
                    void NotifyInstructionPointerTerminated(int instructionPointerId)
                    {
                        foreach (var __fingerprint in __fingerprintMap.Values)
                            if (__fingerprint is {{Names.IFungeInstructionPointerLifecycle}} __lifecycle)
                                __lifecycle.OnInstructionPointerTerminated(instructionPointerId);
                    }
        """ : "";

        // Pre-compute fingerprint case bodies to avoid nesting $$"""...""" templates
        var fingerprintLoadCaseBody = (fingerprintSupport, runWithLogging) switch
        {
            (true, true) => $$"""
                                         int __n = ip.StackStack.Pop();
                                         int __handprint = 0;
                                         for (int i = 0; i < __n; i++)
                                             __handprint = (__handprint << 8) | (ip.StackStack.Pop() & 0xFF);
                                         if (!__fingerprintMap.TryGetValue(__handprint, out var __fp))
                                         {
                                             ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                             break;
                                         }
                                         foreach (var __kvp in __fp.Instructions)
                                         {
                                             {{Names.Stack}}<{{Names.FingerprintInstructionDefinition}}>? __semStack;
                                             if (!ip.Semantics.TryGetValue(__kvp.Key, out __semStack))
                                                 ip.Semantics[__kvp.Key] = __semStack = new {{Names.Stack}}<{{Names.FingerprintInstructionDefinition}}>();
                                             __semStack.Push(__kvp.Value);
                                         }
                                         Log.LogFingerprintLoaded(__logger, ip.Id, $"0x{__handprint:X8}");
                                         ip.StackStack.Push(__handprint);
                                         ip.StackStack.Push(1);
                                     """,
            (true, false) => $$"""
                                         int __n = ip.StackStack.Pop();
                                         int __handprint = 0;
                                         for (int i = 0; i < __n; i++)
                                             __handprint = (__handprint << 8) | (ip.StackStack.Pop() & 0xFF);
                                         if (!__fingerprintMap.TryGetValue(__handprint, out var __fp))
                                         {
                                             ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                             break;
                                         }
                                         foreach (var __kvp in __fp.Instructions)
                                         {
                                             {{Names.Stack}}<{{Names.FingerprintInstructionDefinition}}>? __semStack;
                                             if (!ip.Semantics.TryGetValue(__kvp.Key, out __semStack))
                                                 ip.Semantics[__kvp.Key] = __semStack = new {{Names.Stack}}<{{Names.FingerprintInstructionDefinition}}>();
                                             __semStack.Push(__kvp.Value);
                                         }
                                         ip.StackStack.Push(__handprint);
                                         ip.StackStack.Push(1);
                                     """,
            (false, true) => """
                                         int __n = ip.StackStack.Pop();
                                         var __fpName = "";
                                         for (int i = 0; i < __n; i++)
                                         {
                                             var __v = ip.StackStack.Pop();
                                             if (__v >= 0x20 && __v <= 0x7E) __fpName += (char)__v;
                                             else __fpName += "\\x" + __v.ToString("X2");
                                         }
                                         Log.LogFingerprintLoaded(__logger, ip.Id, __fpName);
                                         ip.StackStack.Push(0);
                                         ip.StackStack.Push(1);
                                     """,
            _ => """
                                         int __n = ip.StackStack.Pop();
                                         for (int i = 0; i < __n; i++)
                                             ip.StackStack.Pop();
                                         ip.StackStack.Push(0);
                                         ip.StackStack.Push(1);
                                     """,
        };

        var fingerprintUnloadCaseBody = (fingerprintSupport, runWithLogging) switch
        {
            (true, true) => """
                                         int __n = ip.StackStack.Pop();
                                         int __handprint = 0;
                                         for (int i = 0; i < __n; i++)
                                             __handprint = (__handprint << 8) | (ip.StackStack.Pop() & 0xFF);
                                         if (!__fingerprintMap.TryGetValue(__handprint, out var __fp))
                                         {
                                             ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                             break;
                                         }
                                         foreach (var __kvp in __fp.Instructions)
                                         {
                                             if (ip.Semantics.TryGetValue(__kvp.Key, out var __semStack) && __semStack.Count > 0)
                                                 __semStack.Pop();
                                         }
                                         Log.LogFingerprintUnloaded(__logger, ip.Id, $"0x{__handprint:X8}");
                                         ip.StackStack.Push(__handprint);
                                         ip.StackStack.Push(1);
                                     """,
            (true, false) => """
                                         int __n = ip.StackStack.Pop();
                                         int __handprint = 0;
                                         for (int i = 0; i < __n; i++)
                                             __handprint = (__handprint << 8) | (ip.StackStack.Pop() & 0xFF);
                                         if (!__fingerprintMap.TryGetValue(__handprint, out var __fp))
                                         {
                                             ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                             break;
                                         }
                                         foreach (var __kvp in __fp.Instructions)
                                         {
                                             if (ip.Semantics.TryGetValue(__kvp.Key, out var __semStack) && __semStack.Count > 0)
                                                 __semStack.Pop();
                                         }
                                         ip.StackStack.Push(__handprint);
                                         ip.StackStack.Push(1);
                                     """,
            (false, true) => """
                                         int __n = ip.StackStack.Pop();
                                         var __fpName = "";
                                         for (int i = 0; i < __n; i++)
                                         {
                                             var __v = ip.StackStack.Pop();
                                             if (__v >= 0x20 && __v <= 0x7E) __fpName += (char)__v;
                                             else __fpName += "\\x" + __v.ToString("X2");
                                         }
                                         Log.LogFingerprintUnloaded(__logger, ip.Id, __fpName);
                                         ip.StackStack.Push(0);
                                         ip.StackStack.Push(1);
                                     """,
            _ => """
                                         int __n = ip.StackStack.Pop();
                                         for (int i = 0; i < __n; i++)
                                             ip.StackStack.Pop();
                                         ip.StackStack.Push(0);
                                         ip.StackStack.Push(1);
                                     """,
        };

        var fingerprintDispatch = fungeTypes.FingerprintDefinitionHasInvokeAsync
            ? "__semStack.Peek().InvokeAsync(__ctx, ct)"
            : "__semStack.Peek().Handler(__ctx)";
        var fingerprintAZDispatch = fingerprintSupport
            ? $$"""
                                     if (cell >= 'A' && cell <= 'Z')
                                     {
                                         var __letter = (char)cell;
                                         {{Names.Stack}}<{{Names.FingerprintInstructionDefinition}}>? __semStack;
                                         if (ip.Semantics.TryGetValue(__letter, out __semStack) && __semStack.Count > 0) {
                                            var __ctx = CreateRuntimeFungeExecutionContext(ip, input, hasInput, hasOutput, writeOutputChar, GetCell, SetCell, rng);
                                            var task = {{fingerprintDispatch}};
                                            task.AsTask().GetAwaiter().GetResult();
                                            if (__ctx.SuppressAdvanceRequested)
                                                suppressAdvance = true;

                                         } else
                                             ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                     }
               """
            : "                                 if (cell >= 'A' && cell <= 'Z') ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);";

        var runtimeRandomSource = $$"""
                {{GeneratedCodeAttributeSource}}
                private sealed class RuntimeRandomSource
                {
                    private readonly object _sync = new object();
                    private {{Names.Random}} _random = new {{Names.Random}}();

                    internal uint NextUInt32(uint exclusiveUpperBound)
                    {
                        if (exclusiveUpperBound == 0)
                            throw new {{Names.ArgumentOutOfRangeException}}(nameof(exclusiveUpperBound));

                        lock (_sync)
                        {
                            uint limit = uint.MaxValue - uint.MaxValue % exclusiveUpperBound;
                            while (true)
                            {
                                var candidate = NextRawUInt32();
                                if (candidate < limit)
                                    return candidate % exclusiveUpperBound;
                            }
                        }
                    }

                    internal float NextSingle()
                    {
                        // One raw draw, as in the Processor runtime, so
                        // both runtimes derive the same sequence from a seed.
                        lock (_sync)
                            return (NextRawUInt32() >> 8) * (1.0f / 16777216.0f);
                    }

                    internal void Reseed(uint seed)
                    {
                        lock (_sync)
                            _random = new {{Names.Random}}(unchecked((int)seed));
                    }

                    internal void Reseed()
                    {
                        lock (_sync)
                            _random = new {{Names.Random}}();
                    }

                    uint NextRawUInt32()
                    {
                        var bytes = new byte[4];
                        _random.NextBytes(bytes);
                        return {{Names.BitConverter}}.ToUInt32(bytes, 0);
                    }
                }
        """;

        var runtimeExecutionContext = fingerprintSupport ? $$"""
                {{GeneratedCodeAttributeSource}}
                private static RuntimeFungeExecutionContext CreateRuntimeFungeExecutionContext(RuntimeIp ip, {{Names.TextReader}} input, bool hasInput, bool hasOutput, {{Names.Action}}<int> writeOutputChar, {{Names.Func}}<int, int, int, int> getCell, {{Names.Action}}<int, int, int, int> setCell, RuntimeRandomSource rng)
                {
                    if (hasInput && hasOutput)
                        return new RuntimeFungeIoExecutionContext(ip, input, writeOutputChar, getCell, setCell, rng);
                    if (hasInput)
                        return new RuntimeFungeInputExecutionContext(ip, input, getCell, setCell, rng);
                    if (hasOutput)
                        return new RuntimeFungeOutputExecutionContext(ip, writeOutputChar, getCell, setCell, rng);
                    return new RuntimeFungeExecutionContext(ip, getCell, setCell, rng);
                }

                {{GeneratedCodeAttributeSource}}
                private class RuntimeFungeExecutionContext{{runtimeExecutionContextInterfaces}}
                {
                    readonly RuntimeIp _ip;
                    readonly {{Names.Func}}<int, int, int, int> _getCell;
                    readonly {{Names.Action}}<int, int, int, int> _setCell;
                    readonly RuntimeRandomSource _random;
                    internal RuntimeFungeExecutionContext(RuntimeIp ip, {{Names.Func}}<int, int, int, int> getCell, {{Names.Action}}<int, int, int, int> setCell, RuntimeRandomSource rng)
                    {
                        _ip = ip;
                        _getCell = getCell;
                        _setCell = setCell;
                        _random = rng;
                    }
                    public void Push(int value) => _ip.StackStack.Push(value);
                    public int Pop() => _ip.StackStack.Pop();
                    public int Peek() => _ip.StackStack.Peek();
                    public int InstructionPointerId => _ip.Id;
                    public int StackDepth => _ip.StackStack.TOSS.Count;
                    public (int X, int Y, int Z) PopVector()
                    {
                        int z = _ip.StackStack.Pop(), y = _ip.StackStack.Pop(), x = _ip.StackStack.Pop();
                        return (x, y, z);
                    }
                    public void PushVector(int x, int y, int z)
                    {
                        _ip.StackStack.Push(x);
                        _ip.StackStack.Push(y);
                        _ip.StackStack.Push(z);
                    }
                    public int Dimensions => 3;
                    public (int X, int Y, int Z) StorageOffset => (_ip.Offset.X, _ip.Offset.Y, _ip.Offset.Z);
                    public int GetCell(int x, int y, int z) => _getCell(x, y, z);
                    public void SetCell(int x, int y, int z, int value) => _setCell(x, y, z, value);
                    public uint NextUInt32(uint exclusiveUpperBound) => _random.NextUInt32(exclusiveUpperBound);
                    public float NextSingle() => _random.NextSingle();
                    public void Reseed(uint seed) => _random.Reseed(seed);
                    public void Reseed() => _random.Reseed();
                    public (int X, int Y, int Z) Position { get => _ip.Position; set => _ip.Position = value; }
                    public (int X, int Y, int Z) Delta { get => _ip.Delta; set => _ip.Delta = value; }
                    internal bool SuppressAdvanceRequested { get; private set; }
                    public void SuppressAdvance() => SuppressAdvanceRequested = true;
                    public void PushSemantic(char letter, {{Names.FingerprintInstructionDefinition}} instruction)
                    {
                        {{Names.Stack}}<{{Names.FingerprintInstructionDefinition}}>? semStack;
                        if (!_ip.Semantics.TryGetValue(letter, out semStack))
                            _ip.Semantics[letter] = semStack = new {{Names.Stack}}<{{Names.FingerprintInstructionDefinition}}>();
                        semStack.Push(instruction);
                    }
                    public {{Names.FingerprintInstructionDefinition}}? PopSemantic(char letter)
                        => _ip.Semantics.TryGetValue(letter, out var semStack) && semStack.Count > 0 ? semStack.Pop() : ({{Names.FingerprintInstructionDefinition}}?)null;
                    public {{Names.FingerprintInstructionDefinition}}? PeekSemantic(char letter)
                        => _ip.Semantics.TryGetValue(letter, out var semStack) && semStack.Count > 0 ? semStack.Peek() : ({{Names.FingerprintInstructionDefinition}}?)null;
                    public bool HoverMode { get => _ip.HoverMode; set => _ip.HoverMode = value; }
                    public bool InvertMode { get => _ip.InvertMode; set => _ip.InvertMode = value; }
                    public bool QueueMode { get => _ip.QueueMode; set => _ip.QueueMode = value; }
                    public bool SwitchMode { get => _ip.SwitchMode; set => _ip.SwitchMode = value; }
                    public void Reflect() => _ip.Delta = (-_ip.Delta.X, -_ip.Delta.Y, -_ip.Delta.Z);
                }

                {{GeneratedCodeAttributeSource}}
                private sealed class RuntimeFungeInputExecutionContext : RuntimeFungeExecutionContext{{runtimeInputContextSuffix}}
                {
                    readonly {{Names.TextReader}} _input;
                    internal RuntimeFungeInputExecutionContext(RuntimeIp ip, {{Names.TextReader}} input, {{Names.Func}}<int, int, int, int> getCell, {{Names.Action}}<int, int, int, int> setCell, RuntimeRandomSource rng) : base(ip, getCell, setCell, rng) => _input = input;
                    public {{Names.Task}}<string?> ReadLineAsync() => {{Names.Task}}.FromResult(_input.ReadLine());
                    public {{Names.Task}}<char> ReadCharAsync() => {{Names.Task}}.FromResult((char)_input.Read());
                    public {{Names.Task}}<int> ReadIntAsync()
                    {
                        var line = _input.ReadLine();
                        if (line is null)
                            return {{Names.Task}}.FromResult<int?>(null).ContinueWith(t => t.Result ?? 0);
                        if (int.TryParse(line, out var value))
                            return {{Names.Task}}.FromResult(value);
                        return {{Names.Task}}.FromResult<int?>(null).ContinueWith(t => t.Result ?? 0);
                    }
                    // The generated runtime reads synchronously, so
                    // the token is observed before the read starts; a
                    // read already blocked on the reader cannot be
                    // interrupted until it returns.
                    public {{Names.Task}}<string?> ReadLineAsync({{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled<string?>(cancellationToken);
                        return ReadLineAsync();
                    }
                    public {{Names.Task}}<char> ReadCharAsync({{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled<char>(cancellationToken);
                        return ReadCharAsync();
                    }
                    public {{Names.Task}}<int> ReadIntAsync({{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled<int>(cancellationToken);
                        return ReadIntAsync();
                    }
                }

                {{GeneratedCodeAttributeSource}}
                private sealed class RuntimeFungeOutputExecutionContext : RuntimeFungeExecutionContext{{runtimeOutputContextSuffix}}
                {
                    readonly {{Names.Action}}<int> _writeOutputChar;
                    internal RuntimeFungeOutputExecutionContext(RuntimeIp ip, {{Names.Action}}<int> writeOutputChar, {{Names.Func}}<int, int, int, int> getCell, {{Names.Action}}<int, int, int, int> setCell, RuntimeRandomSource rng) : base(ip, getCell, setCell, rng) => _writeOutputChar = writeOutputChar;
                    public {{Names.Task}} WriteStringAsync(string value)
                    {
                        for (int i = 0; i < value.Length; i++)
                            _writeOutputChar(value[i]);
                        return {{Names.Task}}.CompletedTask;
                    }
                    public {{Names.Task}} WriteLineAsync(string value) => WriteStringAsync(value + {{Names.Environment}}.NewLine);
                    public {{Names.Task}} WriteCharAsync(char value)
                    {
                        _writeOutputChar(value);
                        return {{Names.Task}}.CompletedTask;
                    }
                    public {{Names.Task}} WriteIntAsync(int value) => WriteStringAsync(value.ToString());
                    public {{Names.Task}} WriteStringAsync(string value, {{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled(cancellationToken);
                        return WriteStringAsync(value);
                    }
                    public {{Names.Task}} WriteLineAsync(string value, {{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled(cancellationToken);
                        return WriteLineAsync(value);
                    }
                    public {{Names.Task}} WriteCharAsync(char value, {{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled(cancellationToken);
                        return WriteCharAsync(value);
                    }
                    public {{Names.Task}} WriteIntAsync(int value, {{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled(cancellationToken);
                        return WriteIntAsync(value);
                    }
                }

                {{GeneratedCodeAttributeSource}}
                private sealed class RuntimeFungeIoExecutionContext : RuntimeFungeExecutionContext{{runtimeIoContextSuffix}}
                {
                    readonly {{Names.TextReader}} _input;
                    readonly {{Names.Action}}<int> _writeOutputChar;
                    internal RuntimeFungeIoExecutionContext(RuntimeIp ip, {{Names.TextReader}} input, {{Names.Action}}<int> writeOutputChar, {{Names.Func}}<int, int, int, int> getCell, {{Names.Action}}<int, int, int, int> setCell, RuntimeRandomSource rng) : base(ip, getCell, setCell, rng)
                    {
                        _input = input;
                        _writeOutputChar = writeOutputChar;
                    }

                    public {{Names.Task}}<string?> ReadLineAsync() => {{Names.Task}}.FromResult(_input.ReadLine());
                    public {{Names.Task}}<char> ReadCharAsync() => {{Names.Task}}.FromResult((char)_input.Read());
                    public {{Names.Task}}<int> ReadIntAsync()
                    {
                        var line = _input.ReadLine();
                        if (line is null)
                            return {{Names.Task}}.FromResult<int?>(null).ContinueWith(t => t.Result ?? 0);
                        if (int.TryParse(line, out var value))
                            return {{Names.Task}}.FromResult(value);
                        return {{Names.Task}}.FromResult<int?>(null).ContinueWith(t => t.Result ?? 0);
                    }
                    // The generated runtime reads synchronously, so
                    // the token is observed before the read starts; a
                    // read already blocked on the reader cannot be
                    // interrupted until it returns.
                    public {{Names.Task}}<string?> ReadLineAsync({{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled<string?>(cancellationToken);
                        return ReadLineAsync();
                    }
                    public {{Names.Task}}<char> ReadCharAsync({{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled<char>(cancellationToken);
                        return ReadCharAsync();
                    }
                    public {{Names.Task}}<int> ReadIntAsync({{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled<int>(cancellationToken);
                        return ReadIntAsync();
                    }

                    public {{Names.Task}} WriteStringAsync(string value)
                    {
                        for (int i = 0; i < value.Length; i++)
                            _writeOutputChar(value[i]);
                        return {{Names.Task}}.CompletedTask;
                    }
                    public {{Names.Task}} WriteLineAsync(string value) => WriteStringAsync(value + {{Names.Environment}}.NewLine);
                    public {{Names.Task}} WriteCharAsync(char value)
                    {
                        _writeOutputChar(value);
                        return {{Names.Task}}.CompletedTask;
                    }
                    public {{Names.Task}} WriteIntAsync(int value) => WriteStringAsync(value.ToString());
                    public {{Names.Task}} WriteStringAsync(string value, {{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled(cancellationToken);
                        return WriteStringAsync(value);
                    }
                    public {{Names.Task}} WriteLineAsync(string value, {{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled(cancellationToken);
                        return WriteLineAsync(value);
                    }
                    public {{Names.Task}} WriteCharAsync(char value, {{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled(cancellationToken);
                        return WriteCharAsync(value);
                    }
                    public {{Names.Task}} WriteIntAsync(int value, {{Names.CancellationToken}} cancellationToken)
                    {
                        if (cancellationToken.IsCancellationRequested) return {{Names.Task}}.FromCanceled(cancellationToken);
                        return WriteIntAsync(value);
                    }
                }
        """ : "";

        sb.AppendLine($$"""
        namespace Esolang.Funge.__Generated
        {
            [{{Names.EditorBrowsable}}({{Names.EditorBrowsableState}}.Never)]
            {{GeneratedCodeAttributeSource}}
            {{toplevelModifiers}} static class FungeRuntime
            {
        {{BuildRuntimeFacadeMethods(features)}}
        {{logMessages}}
        {{runtimeRandomSource}}
                {{GeneratedCodeAttributeSource}}
                private sealed class RuntimeIntDeque
                {
                    private int[] _items = new int[0];
                    private int _head;
                    private int _count;
                    internal RuntimeIntDeque() { }
                    internal RuntimeIntDeque(RuntimeIntDeque other)
                    {
                        for (int i = 0; i < other._count; i++)
                            PushBack(other._items[(other._head + i) & (other._items.Length - 1)]);
                    }
                    internal int Count => _count;
                    internal void PushFront(int value)
                    {
                        if (_count == _items.Length) Grow();
                        _head = (_head - 1) & (_items.Length - 1);
                        _items[_head] = value;
                        _count++;
                    }
                    internal void PushBack(int value)
                    {
                        if (_count == _items.Length) Grow();
                        _items[(_head + _count) & (_items.Length - 1)] = value;
                        _count++;
                    }
                    internal int PopFront()
                    {
                        int value = _items[_head];
                        _head = (_head + 1) & (_items.Length - 1);
                        _count--;
                        return value;
                    }
                    internal int PopBack()
                    {
                        _count--;
                        return _items[(_head + _count) & (_items.Length - 1)];
                    }
                    internal int PeekFront() => _items[_head];
                    internal int PeekBack() => _items[(_head + _count - 1) & (_items.Length - 1)];
                    internal void Clear() { _head = 0; _count = 0; }
                    internal int[] ToArray()
                    {
                        int[] result = new int[_count];
                        CopyTo(result);
                        return result;
                    }
                    private void Grow()
                    {
                        int[] grown = new int[_items.Length == 0 ? 4 : _items.Length * 2];
                        CopyTo(grown);
                        _items = grown;
                        _head = 0;
                    }
                    private void CopyTo(int[] destination)
                    {
                        int firstLength = {{Names.Math}}.Min(_count, _items.Length - _head);
                        {{Names.Array}}.Copy(_items, _head, destination, 0, firstLength);
                        {{Names.Array}}.Copy(_items, 0, destination, firstLength, _count - firstLength);
                    }
                }

                {{GeneratedCodeAttributeSource}}
                private sealed class RuntimeStackStack
                {
                    private readonly {{Names.LinkedList}}<RuntimeIntDeque> _stacks = new {{Names.LinkedList}}<RuntimeIntDeque>();
                    internal RuntimeStackStack() => _stacks.AddFirst(new RuntimeIntDeque());
                    internal RuntimeStackStack({{Names.LinkedList}}<RuntimeIntDeque> stacks, bool invertMode, bool queueMode)
                    {
                        foreach (var stack in stacks)
                            _stacks.AddLast(new RuntimeIntDeque(stack));
                        InvertMode = invertMode;
                        QueueMode = queueMode;
                    }
                    internal bool InvertMode;
                    internal bool QueueMode;
                    internal RuntimeIntDeque TOSS => _stacks.First!.Value;
                    internal RuntimeIntDeque SOSS => _stacks.First!.Next!.Value;
                    internal bool HasSOSS => _stacks.Count >= 2;
                    internal int StackCount => _stacks.Count;
                    internal {{Names.IEnumerable}}<RuntimeIntDeque> AllStacks => _stacks;
                    internal void Push(int value)
                    {
                        if (InvertMode) TOSS.PushBack(value);
                        else TOSS.PushFront(value);
                    }
                    internal int Pop()
                    {
                        var toss = TOSS;
                        if (toss.Count == 0) return 0;
                        return QueueMode ? toss.PopBack() : toss.PopFront();
                    }
                    internal int Peek()
                    {
                        var toss = TOSS;
                        if (toss.Count == 0) return 0;
                        return QueueMode ? toss.PeekBack() : toss.PeekFront();
                    }
                    internal void PushSoss(int value) => SOSS.PushFront(value);
                    internal int PopSoss()
                    {
                        var soss = SOSS;
                        if (soss.Count == 0) return 0;
                        return soss.PopFront();
                    }
                    internal void ClearToss() => TOSS.Clear();
                    internal void PushNewStack() => _stacks.AddFirst(new RuntimeIntDeque());
                    internal void PopCurrentStack()
                    {
                        if (_stacks.Count > 1)
                            _stacks.RemoveFirst();
                    }
                    internal RuntimeStackStack Clone() => new RuntimeStackStack(_stacks, InvertMode, QueueMode);
                }

                {{GeneratedCodeAttributeSource}}
                private sealed class RuntimeIp
                {
                    internal RuntimeIp(int id) { Id = id; Delta = (1, 0, 0); StackStack = new RuntimeStackStack(); }
                    internal int Id { get; }
                    internal (int X, int Y, int Z) Position;
                    internal (int X, int Y, int Z) Delta;
                    internal (int X, int Y, int Z) Offset;
                    internal RuntimeStackStack StackStack;
                    internal bool StringMode;
                    internal bool IsStopped;
                    internal bool HoverMode;
                    internal bool InvertMode { get => StackStack.InvertMode; set => StackStack.InvertMode = value; }
                    internal bool QueueMode { get => StackStack.QueueMode; set => StackStack.QueueMode = value; }
                    internal bool SwitchMode;
                    internal void ApplyCardinalDirection((int X, int Y, int Z) dir)
                        => Delta = HoverMode ? (Delta.X + dir.X, Delta.Y + dir.Y, Delta.Z + dir.Z) : dir;
        {{(fingerprintSupport ? $$"""
                    internal {{Names.Dictionary}}<char, {{Names.Stack}}<{{Names.FingerprintInstructionDefinition}}>> Semantics = new {{Names.Dictionary}}<char, {{Names.Stack}}<{{Names.FingerprintInstructionDefinition}}>>();
        """
        : "")}}
                    internal RuntimeIp CreateChild(int newId)
                    {
                        var child = new RuntimeIp(newId) { Position = Position, Delta = (-Delta.X, -Delta.Y, -Delta.Z), Offset = Offset, StackStack = StackStack.Clone(), StringMode = StringMode, HoverMode = HoverMode, SwitchMode = SwitchMode };
        {{(fingerprintSupport ? $$"""
                        foreach (var __kvp in Semantics)
                            child.Semantics[__kvp.Key] = new {{Names.Stack}}<{{Names.FingerprintInstructionDefinition}}>(__kvp.Value.Reverse());
        """ : "")}}                        return child;
                    }
                }

                {{GeneratedCodeAttributeSource}}
                private static int RunCore({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, {{Names.TextWriter}} output, bool hasInput, bool hasOutput, {{Names.CancellationToken}} ct, {{Names.IEnumerable}}<string>? args, {{Names.IEnumerable}}<string>? envs{{loggingArgument}}{{fingerprintArgument}})
                {
                    return Execute(cells, minX, minY, minZ, maxX, maxY, maxZ, input, hasInput, hasOutput, (v) => output.Write(v.ToString()), (c) => output.Write((char)c), ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}});
                }

                {{GeneratedCodeAttributeSource}}
                private static {{Names.IEnumerable}}<byte> RunCoreEnumerable({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, bool hasInput, bool hasOutput, {{Names.CancellationToken}} ct, {{Names.IEnumerable}}<string>? args, {{Names.IEnumerable}}<string>? envs{{loggingArgument}}{{fingerprintArgument}})
                {
                    var output = new {{Names.List}}<byte>();
                    Execute(cells, minX, minY, minZ, maxX, maxY, maxZ, input, hasInput, hasOutput, (v) => { foreach(var b in {{Names.Encoding}}.ASCII.GetBytes(v.ToString())) output.Add(b); }, (c) => output.Add((byte)c), ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}});
                    return output;
                }

                {{GeneratedCodeAttributeSource}}
                private static async {{Names.IAsyncEnumerable}}<byte> RunCoreAsyncEnumerable({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, bool hasInput, bool hasOutput, [{{Names.EnumeratorCancellation}}] {{Names.CancellationToken}} ct, {{Names.IEnumerable}}<string>? args, {{Names.IEnumerable}}<string>? envs{{loggingArgument}}{{fingerprintArgument}})
                {
                    var buffer = new {{Names.ConcurrentQueue}}<byte>();
                    var tcs = new {{Names.TaskCompletionSource}}<int>();
                    await {{Names.Task}}.Run(() => {
                        try {
                            Execute(cells, minX, minY, minZ, maxX, maxY, maxZ, input, hasInput, hasOutput, (v) => { foreach(var b in {{Names.Encoding}}.ASCII.GetBytes(v.ToString())) buffer.Enqueue(b); }, (c) => buffer.Enqueue((byte)c), ct, args, envs{{withLoggingArgument}}{{withFingerprintArgument}});
                            tcs.SetResult(0);
                        } catch ({{Names.Exception}} ex) { tcs.SetException(ex); }
                    }, ct);
                    while (!tcs.Task.IsCompleted || !buffer.IsEmpty)
                    {
                        while (buffer.TryDequeue(out var b)) yield return b;
                        if (tcs.Task.IsCompleted) break;
                        await {{Names.Task}}.Delay(10, ct);
                    }
                    await tcs.Task;
                }

                {{GeneratedCodeAttributeSource}}
                private static int Execute({{Names.Dictionary}}<(int, int, int), int> cells, int minX, int minY, int minZ, int maxX, int maxY, int maxZ, {{Names.TextReader}} input, bool hasInput, bool hasOutput, {{Names.Action}}<int> writeOutputInt, {{Names.Action}}<int> writeOutputChar, {{Names.CancellationToken}} ct, {{Names.IEnumerable}}<string>? args, {{Names.IEnumerable}}<string>? envs{{loggingArgument}}{{fingerprintArgument}})
                {
        {{loggingCasts}}
        {{(fingerprintSupport ? $$"""
                    var __fingerprintMap = new {{Names.Dictionary}}<int, {{Names.IFingerprint}}>();
                    if (fingerprints != null)
                        foreach (var __fp0 in fingerprints)
                            __fingerprintMap[__fp0.Handprint] = __fp0;
        """ : "")}}
        {{lifecycleHelpers}}
                    var rng = new RuntimeRandomSource();

                    int exitCode = 0;

                    bool quit = false;

                    {{GeneratedCodeAttributeSource}}
                    int GetCell(int x, int y, int z) => cells.TryGetValue((x, y, z), out var value) ? value : ' ';

                    {{GeneratedCodeAttributeSource}}
                    void SetCell(int x, int y, int z, int value)
                    {
                        if (value == ' ')
                            cells.Remove((x, y, z));
                        else
                            cells[(x, y, z)] = value;
                    }

                    {{GeneratedCodeAttributeSource}}
                    (int X, int Y, int Z) Advance((int X, int Y, int Z) pos, (int X, int Y, int Z) delta)
                    {
                        int nx = pos.X + delta.X, ny = pos.Y + delta.Y, nz = pos.Z + delta.Z;
                        int width = maxX - minX + 1, height = maxY - minY + 1, depth = maxZ - minZ + 1;
                        if (nx < minX) nx = maxX - ((minX - nx - 1) % width); else if (nx > maxX) nx = minX + ((nx - maxX - 1) % width);
                        if (ny < minY) ny = maxY - ((minY - ny - 1) % height); else if (ny > maxY) ny = minY + ((ny - maxY - 1) % height);
                        if (nz < minZ) nz = maxZ - ((minZ - nz - 1) % depth); else if (nz > maxZ) nz = minZ + ((nz - maxZ - 1) % depth);
                        return (nx, ny, nz);
                    }

                    {{GeneratedCodeAttributeSource}}
                    (int X, int Y, int Z) PopVector(RuntimeStackStack stack)
                    {
                        int z = stack.Pop(), y = stack.Pop(), x = stack.Pop();
                        return (x, y, z);
                    }

                    {{GeneratedCodeAttributeSource}}
                    void PushVector(RuntimeStackStack stack, (int X, int Y, int Z) v)
                    {
                        stack.Push(v.X); stack.Push(v.Y); stack.Push(v.Z);
                    }

                    {{GeneratedCodeAttributeSource}}
                    bool TryPopZeroTerminatedString(RuntimeStackStack stack, out string result)
                    {
                        var chars = new {{Names.List}}<char>();
                        while (true)
                        {
                            var value = stack.Pop();
                            if (value == 0) { result = new string(chars.ToArray()); return true; }
                            if (value < char.MinValue || value > char.MaxValue) { result = string.Empty; return false; }
                            chars.Add((char)value);
                        }
                    }

                    {{GeneratedCodeAttributeSource}}
                    void PushSysInfo(RuntimeIp ip, int ipCount, int c)
                    {
                        var items = new {{Names.List}}<int>();
                        items.Add(0x01 | 0x02 | 0x04 | 0x08); // Flags: t, i, o, = supported
                        items.Add(4); // Cell size
                        items.Add(unchecked((int)0x46756E67u)); // handprint "Fung"
                        items.Add(9800); // version
                        items.Add(1); // paradigm
                        items.Add({{Names.Path}}.DirectorySeparatorChar);
                        items.Add(3); // dims
                        items.Add(ip.Id);
                        items.Add(0); // team
                        items.Add(ip.Position.X); items.Add(ip.Position.Y); items.Add(ip.Position.Z);
                        items.Add(ip.Delta.X); items.Add(ip.Delta.Y); items.Add(ip.Delta.Z);
                        items.Add(ip.Offset.X); items.Add(ip.Offset.Y); items.Add(ip.Offset.Z);
                        items.Add(minX); items.Add(minY); items.Add(minZ);
                        items.Add(maxX - minX); items.Add(maxY - minY); items.Add(maxZ - minZ);
                        var now = {{Names.DateTime}}.Now;
                        items.Add(((now.Year - 1900) * 256 * 256) + (now.Month * 256) + now.Day);
                        items.Add((now.Hour * 256 * 256) + (now.Minute * 256) + now.Second);
                        items.Add(ip.StackStack.StackCount);
                        foreach (var stack in ip.StackStack.AllStacks) items.Add(stack.Count);

                        var resolvedArgs = args ?? {{Names.Environment}}.GetCommandLineArgs();
                        foreach (var arg in resolvedArgs)
                        {
                            foreach (var ch in arg) items.Add(ch);
                            items.Add(0);
                        }
                        items.Add(0);

                        var resolvedEnvs = envs ?? {{Names.Environment}}.GetEnvironmentVariables()
                            .Cast<{{Names.DictionaryEntry}}>()
                            .Select(entry => $"{entry.Key}={entry.Value}");
                        foreach (var env in resolvedEnvs)
                        {
                            foreach (var ch in env) items.Add(ch);
                            items.Add(0);
                        }
                        items.Add(0);

                        if (c > 0)
                        {
                            int picked;
                            if (c <= items.Count)
                                picked = items[c - 1];
                            else
                            {
                                var existing = ip.StackStack.TOSS.ToArray();
                                int idx = c - items.Count - 1;
                                picked = idx < existing.Length ? existing[idx] : 0;
                            }
                            ip.StackStack.Push(picked);
                        }
                        else
                        {
                            for (int i = items.Count - 1; i >= 0; i--) ip.StackStack.Push(items[i]);
                        }
                    }

                    {{GeneratedCodeAttributeSource}}
                    bool TryInputFile((int X, int Y, int Z) leastPoint, string fileName, bool binaryMode, out (int X, int Y, int Z) size)
                    {
                        size = (0, 0, 0);
                        byte[] bytes;
                        try { bytes = {{Names.File}}.ReadAllBytes(fileName); } catch { return false; }
                        int x = 0, y = 0, z = 0, maxX = 0, maxY = 0, maxZ = 0;
                        bool wroteAny = false;
                        foreach (var raw in bytes)
                        {
                            int cell = (int)raw;
                            if (!binaryMode)
                            {
                                if (cell == '\r') continue;
                                if (cell == '\n') { x = 0; y++; continue; }
                                if (cell == '\f') { x = 0; y = 0; z++; continue; }
                                if (cell == '\t' || cell == '\v') cell = ' ';
                            }
                            SetCell(leastPoint.X + x, leastPoint.Y + y, leastPoint.Z + z, cell);
                            wroteAny = true;
                            if (x > maxX) maxX = x; if (y > maxY) maxY = y; if (z > maxZ) maxZ = z;
                            x++;
                        }
                        size = wroteAny ? (maxX, maxY, maxZ) : (0, 0, 0);
                        return true;
                    }

                    {{GeneratedCodeAttributeSource}}
                    bool TryOutputFile((int X, int Y, int Z) leastPoint, (int X, int Y, int Z) size, string fileName, bool linearText)
                    {
                        int sx = {{Names.Math}}.Max(0, size.X), sy = {{Names.Math}}.Max(0, size.Y), sz = {{Names.Math}}.Max(0, size.Z);
                        var rows = new {{Names.List}}<string>();
                        for (int z = 0; z <= sz; z++)
                        {
                            for (int y = 0; y <= sy; y++)
                            {
                                var chars = new char[sx + 1];
                                for (int x = 0; x <= sx; x++)
                                {
                                    int c = GetCell(leastPoint.X + x, leastPoint.Y + y, leastPoint.Z + z);
                                    chars[x] = (c >= char.MinValue && c <= char.MaxValue) ? (char)c : ' ';
                                }
                                var row = new string(chars);
                                rows.Add(linearText ? row.TrimEnd(' ') : row);
                            }
                            if (z != sz) rows.Add("\f");
                        }
                        if (linearText) while (rows.Count > 0 && rows[rows.Count - 1].Length == 0) rows.RemoveAt(rows.Count - 1);
                        var text = string.Join("\n", rows);
                        var bytes = text.Select(ch => (byte)(ch & 0xFF)).ToArray();
                        try {
                            {{Names.File}}.WriteAllBytes(fileName, bytes);
                            return true;
                        } catch {
                            return false;
                        }
                    }

                    {{GeneratedCodeAttributeSource}}
                    int ExecuteSystemCommand(string command)
                    {
                        try
                        {
                            var psi = new {{Names.ProcessStartInfo}} {
                                UseShellExecute = false,
                                CreateNoWindow = true
                            };
                            if ({{Names.RuntimeInformation}}.IsOSPlatform({{Names.OSPlatform}}.Windows))
                            {
                                psi.FileName = "cmd.exe";
        #if NETCOREAPP2_1_OR_GREATER || NETSTANDARD2_1_OR_GREATER || NET5_0_OR_GREATER
                                psi.ArgumentList.Add("/c");
                                psi.ArgumentList.Add(command);
        #else
                                psi.Arguments = "/c \"" + command.Replace("\"", "\"\"") + "\"";
        #endif
                            }
                            else
                            {
                                psi.FileName = "/bin/sh";
        #if NETCOREAPP2_1_OR_GREATER || NETSTANDARD2_1_OR_GREATER || NET5_0_OR_GREATER
                                psi.ArgumentList.Add("-c");
                                psi.ArgumentList.Add(command);
        #else
                                psi.Arguments = "-c \"" + command.Replace("\"", "\\\"") + "\"";
        #endif
                            }
                            using var process = {{Names.Process}}.Start(psi);
                            if (process == null) return -1;
                            process.WaitForExit();
                            return process.ExitCode;
                        } catch {
                            return -1;
                        }
                    }

                    void TrySwitchBracket(RuntimeIp ip, int cell, int? overrideCell)
                    {
                        if (!ip.SwitchMode || overrideCell != null) return;
                        int switched = cell == '(' ? ')' : cell == ')' ? '('
                            : cell + (cell is '[' or '{' ? 2 : -2);
                        SetCell(ip.Position.X, ip.Position.Y, ip.Position.Z, switched);
                    }

                    var ips = new {{Names.LinkedList}}<RuntimeIp>();
                    {{GeneratedCodeAttributeSource}}
                    void ExecuteInstruction(RuntimeIp ip, {{Names.LinkedListNode}}<RuntimeIp> ipNode, ref bool suppressAdvance, int? overrideCell)
                    {
                        int cell = overrideCell ?? GetCell(ip.Position.X, ip.Position.Y, ip.Position.Z);
        {{logInstructionCall}}

                        if (ip.StringMode)
                        {
                            if (cell == '"') ip.StringMode = false;
                            else if (cell == ' ' || cell == '\t' || cell == '\f' || cell == '\v')
                            {
                                ip.StackStack.Push(' ');
                                while (true)
                                {
                                    var next = Advance(ip.Position, ip.Delta);
                                    var nextCell = GetCell(next.X, next.Y, next.Z);
                                    if (nextCell == ' ' || nextCell == '\t' || nextCell == '\f' || nextCell == '\v')
                                        ip.Position = next;
                                    else break;
                                }
                            }
                            else ip.StackStack.Push(cell);
                            return;
                        }

                        switch (cell)
                        {
                            case '"':
                                ip.StringMode = true;
                                break;
                            case ' ':
                            case '\t':
                            case '\f':
                            case '\v':
                            case 'z':
                                break;
                            case '!':
                                ip.StackStack.Push(ip.StackStack.Pop() == 0 ? 1 : 0);
                                break;
                            case '$':
                                ip.StackStack.Pop();
                                break;
                            case ':':
                                {
                                    int v = ip.StackStack.Pop();
                                    ip.StackStack.Push(v);
                                    ip.StackStack.Push(v);
                                    break;
                                }
                            case '\\':
                                {
                                    int b = ip.StackStack.Pop();
                                    int a = ip.StackStack.Pop();
                                    ip.StackStack.Push(b);
                                    ip.StackStack.Push(a);
                                    break;
                                }
                            case 'n':
                                ip.StackStack.ClearToss();
                                break;
                            case '+':
                                {
                                    int b = ip.StackStack.Pop();
                                    int a = ip.StackStack.Pop();
                                    ip.StackStack.Push(a + b);
                                    break;
                                }
                            case '-':
                                {
                                    int b = ip.StackStack.Pop();
                                    int a = ip.StackStack.Pop();
                                    ip.StackStack.Push(a - b);
                                    break;
                                }
                            case '*':
                                {
                                    int b = ip.StackStack.Pop();
                                    int a = ip.StackStack.Pop();
                                    ip.StackStack.Push(a * b);
                                    break;
                                }
                            case '/':
                                {
                                    int b = ip.StackStack.Pop();
                                    int a = ip.StackStack.Pop();
                                    ip.StackStack.Push(b == 0 ? 0 : a / b);
                                    break;
                                }
                            case '%':
                                {
                                    int b = ip.StackStack.Pop();
                                    int a = ip.StackStack.Pop();
                                    ip.StackStack.Push(b == 0 ? 0 : a % b);
                                    break;
                                }
                            case '`':
                                {
                                    int b = ip.StackStack.Pop();
                                    int a = ip.StackStack.Pop();
                                    ip.StackStack.Push(a > b ? 1 : 0);
                                    break;
                                }
                            case '0':
                            case '1':
                            case '2':
                            case '3':
                            case '4':
                            case '5':
                            case '6':
                            case '7':
                            case '8':
                            case '9':
                                ip.StackStack.Push(cell - '0');
                                break;
                            case 'a':
                            case 'b':
                            case 'c':
                            case 'd':
                            case 'e':
                            case 'f':
                                ip.StackStack.Push(cell - 'a' + 10);
                                break;
                            case '>':
                                ip.ApplyCardinalDirection((1, 0, 0));
                                break;
                            case '<':
                                ip.ApplyCardinalDirection((-1, 0, 0));
                                break;
                            case '^':
                                ip.ApplyCardinalDirection((0, -1, 0));
                                break;
                            case 'v':
                                ip.ApplyCardinalDirection((0, 1, 0));
                                break;
                            case 'h':
                                ip.ApplyCardinalDirection((0, 0, -1));
                                break;
                            case 'l':
                                ip.ApplyCardinalDirection((0, 0, 1));
                                break;
                            case '?':
                                switch (rng.NextUInt32(6))
                                {
                                    case 0:
                                        ip.Delta = (1, 0, 0);
                                        break;
                                    case 1:
                                        ip.Delta = (-1, 0, 0);
                                        break;
                                    case 2:
                                        ip.Delta = (0, -1, 0);
                                        break;
                                    case 3:
                                        ip.Delta = (0, 1, 0);
                                        break;
                                    case 4:
                                        ip.Delta = (0, 0, -1);
                                        break;
                                    default:
                                        ip.Delta = (0, 0, 1);
                                        break;
                                }
                                break;
                            case 'm':
                                {
                                    int v = ip.StackStack.Pop();
                                    ip.ApplyCardinalDirection(v == 0 ? (0, 0, 1) : (0, 0, -1));
                                    break;
                                }
                            case '_':
                                {
                                    int v = ip.StackStack.Pop();
                                    ip.ApplyCardinalDirection(v == 0 ? (1, 0, 0) : (-1, 0, 0));
                                    break;
                                }
                            case '|':
                                {
                                    int v = ip.StackStack.Pop();
                                    ip.ApplyCardinalDirection(v == 0 ? (0, 1, 0) : (0, -1, 0));
                                    break;
                                }
                            case '[':
                                TrySwitchBracket(ip, cell, overrideCell);
                                ip.Delta = (ip.Delta.Y, -ip.Delta.X, 0);
                                break;
                            case ']':
                                TrySwitchBracket(ip, cell, overrideCell);
                                ip.Delta = (-ip.Delta.Y, ip.Delta.X, 0);
                                break;
                            case 'r':
                                ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                break;
                            case 'x':
                                {
                                    var v = PopVector(ip.StackStack);
                                    ip.Delta = v;
                                    break;
                                }
                            case 'w':
                                {
                                    int b = ip.StackStack.Pop();
                                    int a = ip.StackStack.Pop();
                                    if (a > b)
                                        ip.Delta = (-ip.Delta.Y, ip.Delta.X, 0);
                                    else if (a < b)
                                        ip.Delta = (ip.Delta.Y, -ip.Delta.X, 0);
                                    break;
                                }
                            case '#':
                                ip.Position = Advance(ip.Position, ip.Delta);
                                break;
                            case 'j':
                                {
                                    int s = ip.StackStack.Pop();
                                    var step = s >= 0 ? ip.Delta : (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                    int count = {{Names.Math}}.Abs(s);
                                    for (int i = 0; i < count; i++)
                                        ip.Position = Advance(ip.Position, step);
                                    // Jump over count cells; the normal advance
                                    // then moves one more (1j acts like #).
                                    break;
                                }
                            case ';':
                                {
                                    ip.Position = Advance(ip.Position, ip.Delta);
                                    while (GetCell(ip.Position.X, ip.Position.Y, ip.Position.Z) != ';')
                                        ip.Position = Advance(ip.Position, ip.Delta);
                                    break;
                                }
                            case '\'':
                                {
                                    ip.Position = Advance(ip.Position, ip.Delta);
                                    ip.StackStack.Push(GetCell(ip.Position.X, ip.Position.Y, ip.Position.Z));
                                    break;
                                }
                            case 's':
                                {
                                    int sv = ip.StackStack.Pop();
                                    ip.Position = Advance(ip.Position, ip.Delta);
                                    SetCell(ip.Position.X, ip.Position.Y, ip.Position.Z, sv);
                                    break;
                                }
                            case 'g':
                                {
                                    int z = ip.StackStack.Pop();
                                    int y = ip.StackStack.Pop();
                                    int x = ip.StackStack.Pop();
                                    ip.StackStack.Push(GetCell(x + ip.Offset.X, y + ip.Offset.Y, z + ip.Offset.Z));
                                    break;
                                }
                            case 'p':
                                {
                                    int z = ip.StackStack.Pop();
                                    int y = ip.StackStack.Pop();
                                    int x = ip.StackStack.Pop();
                                    int v = ip.StackStack.Pop();
                                    SetCell(x + ip.Offset.X, y + ip.Offset.Y, z + ip.Offset.Z, v);
                                    break;
                                }
                            case '.':
                                if (!hasOutput)
                                    throw new {{Names.InvalidOperationException}}("Output '.' without an output interface");
                                writeOutputInt(ip.StackStack.Pop());
                                writeOutputChar(' ');
                                break;
                            case ',':
                                if (!hasOutput)
                                    throw new {{Names.InvalidOperationException}}("Output ',' without an output interface");
                                writeOutputChar(ip.StackStack.Pop());
                                break;
                            case '&':
                                if (!hasInput)
                                    throw new {{Names.InvalidOperationException}}("Input '&' without an input interface");
                                var line = input.ReadLine();
                                if (line == null)
                                    ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                else
                                {
                                    int v;
                                    ip.StackStack.Push(int.TryParse(line.Trim(), out v) ? v : 0);
                                }
                                break;
                            case '~':
                                if (!hasInput) 
                                    throw new {{Names.InvalidOperationException}}("Input '~' without an input interface");
                                int ch = input.Read();
                                if (ch < 0)
                                    ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                else
                                    ip.StackStack.Push(ch);
                                break;
                            case 'i':
                                {
                                    if (!TryPopZeroTerminatedString(ip.StackStack, out var fileName))
                                    {
                                        ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                        break;
                                    }
                                    int flags = ip.StackStack.Pop();
                                    var va = PopVector(ip.StackStack);
                                    var actualVa = (va.X + ip.Offset.X, va.Y + ip.Offset.Y, va.Z + ip.Offset.Z);
                                    if (!TryInputFile(actualVa, fileName, (flags & 1) != 0, out var vb))
                                    {
                                        ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                        break;
                                    }
                                    PushVector(ip.StackStack, va);
                                    PushVector(ip.StackStack, vb);
                                    break;
                                }
                            case 'o':
                                {
                                    if (!TryPopZeroTerminatedString(ip.StackStack, out var fileName))
                                    {
                                        ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                        break;
                                    }
                                    int flags = ip.StackStack.Pop();
                                    var vb = PopVector(ip.StackStack);
                                    var va = PopVector(ip.StackStack);
                                    var actualVa = (va.X + ip.Offset.X, va.Y + ip.Offset.Y, va.Z + ip.Offset.Z);
                                    if (!TryOutputFile(actualVa, vb, fileName, (flags & 1) != 0))
                                        ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                    break;
                                }
                            case '@':
                                ip.IsStopped = true;
                                break;
                            case 'q':
                                exitCode = ip.StackStack.Pop();
                                quit = true;
                                break;
                            case 'k':
                                {
                                    int n = ip.StackStack.Pop();
                                    var instrPos = Advance(ip.Position, ip.Delta);
                                    while (true)
                                    {
                                        int c = GetCell(instrPos.X, instrPos.Y, instrPos.Z);
                                        if (c == ' ' || c == '\t' || c == '\f' || c == '\v')
                                            instrPos = Advance(instrPos, ip.Delta);
                                        else if (c == ';')
                                        {
                                            instrPos = Advance(instrPos, ip.Delta);
                                            while (GetCell(instrPos.X, instrPos.Y, instrPos.Z) != ';')
                                                instrPos = Advance(instrPos, ip.Delta);
                                            instrPos = Advance(instrPos, ip.Delta);
                                        } else 
                                            break;
                                    }
                                    if (n == 0)
                                        ip.Position = instrPos;
                                    else
                                    {
                                        int operand = GetCell(instrPos.X, instrPos.Y, instrPos.Z); 
                                        for (int i = 0; i < n && !ip.IsStopped && !quit; i++)
                                        {
                                            bool dummy = false;
                                            ExecuteInstruction(ip, ipNode, ref dummy, operand);
                                        }
                                    }
                                    break;
                                }
                            case 't':
                                {
                                    var child = ip.CreateChild(ips.Count);
                                    // The child starts moving from the 't' cell in
                                    // its reflected direction; without this step it
                                    // would execute 't' again and split forever.
                                    child.Position = Advance(child.Position, child.Delta);
        {{(fingerprintSupport && fungeTypes.IFungeInstructionPointerLifecycle is not null ? """
                                    NotifyInstructionPointerCloned(ip.Id, child.Id);
        """ : "")}}
                                    ips.AddAfter(ipNode, child);
                                    break;
                                }
                            case '{':
                                {
                                    TrySwitchBracket(ip, cell, overrideCell);
                                    int n = ip.StackStack.Pop();
                                    var items = new {{Names.List}}<int>();
                                    if (n > 0)
                                        for (int i = 0; i < n; i++)
                                            items.Add(ip.StackStack.Pop());
                                    ip.StackStack.Push(ip.Offset.X);
                                    ip.StackStack.Push(ip.Offset.Y);
                                    ip.StackStack.Push(ip.Offset.Z);
                                    ip.StackStack.PushNewStack();
                                    if (n > 0) 
                                        for (int i = items.Count - 1; i >= 0; i--)
                                            ip.StackStack.Push(items[i]);
                                    else if (n < 0) 
                                    {
                                        if (ip.StackStack.HasSOSS)
                                            for (int i = 0; i < -n; i++)
                                                ip.StackStack.PushSoss(0);
                                    }
                                    ip.Offset = Advance(ip.Position, ip.Delta);
                                    break;
                                }
                            case '}':
                                {
                                    TrySwitchBracket(ip, cell, overrideCell);
                                    int n = ip.StackStack.Pop();
                                    if (!ip.StackStack.HasSOSS) { ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z); break; }
                                    var items = new {{Names.List}}<int>();
                                    for (int i = 0; i < {{Names.Math}}.Max(0, n); i++) items.Add(ip.StackStack.Pop());
                                    ip.StackStack.PopCurrentStack();
                                    int oz = ip.StackStack.Pop(), oy = ip.StackStack.Pop(), ox = ip.StackStack.Pop();
                                    ip.Offset = (ox, oy, oz);
                                    if (n < 0) for (int i = 0; i < -n; i++) ip.StackStack.Pop();
                                    for (int i = items.Count - 1; i >= 0; i--) ip.StackStack.Push(items[i]);
                                    break;
                                }
                            case 'u':
                                {
                                    int n = ip.StackStack.Pop();
                                    if (!ip.StackStack.HasSOSS)
                                    {
                                        ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                        break;
                                    }
                                    if (n > 0) for (int i = 0; i < n; i++) ip.StackStack.Push(ip.StackStack.PopSoss());
                                    else if (n < 0) for (int i = 0; i < -n; i++) ip.StackStack.PushSoss(ip.StackStack.Pop());
                                    break;
                                }
                            case 'y':
                                {
                                    int c = ip.StackStack.Pop();
                                    {{(runWithLogging ? "Log.LogSysInfoRequested(__logger, ip.Id, c);" : "")}}
                                    PushSysInfo(ip, ips.Count, c);
                                    break;
                                }
                            case '(':
                                 {
                                     TrySwitchBracket(ip, cell, overrideCell);
                                     {{fingerprintLoadCaseBody}}
                                     break;
                                 }
                             case ')':
                                 {
                                     TrySwitchBracket(ip, cell, overrideCell);
                                     {{fingerprintUnloadCaseBody}}
                                     break;
                                 }
                             case '=':
                                {
                                    if (!TryPopZeroTerminatedString(ip.StackStack, out var cmd))
                                    {
                                        ip.Delta = (-ip.Delta.X, -ip.Delta.Y, -ip.Delta.Z);
                                        break;
                                    }
                                    ip.StackStack.Push(ExecuteSystemCommand(cmd));
                                    break;
                                }
                             default:
                                 {{fingerprintAZDispatch}}
                                 break;
                        }
                    }

                    ips.AddFirst(new RuntimeIp(0));
                    try
                    {
                        while (ips.Count > 0 && !quit)
                        {
                            ct.ThrowIfCancellationRequested();
                            var node = ips.First;
                            while (node != null && !quit)
                            {
                                var nextNode = node.Next;
                                var ip = node.Value;
                                bool suppressAdvance = false;
                                ExecuteInstruction(ip, node, ref suppressAdvance, null);
                                if (ip.IsStopped || quit)
                                {
        {{(fingerprintSupport && fungeTypes.IFungeInstructionPointerLifecycle is not null ? """
                                    NotifyInstructionPointerTerminated(ip.Id);
        """ : "")}}
                                    ips.Remove(node);
                                }
                                else if (!suppressAdvance)
                                    ip.Position = Advance(ip.Position, ip.Delta);
                                node = nextNode;
                            }
                        }
                    }
                    finally
                    {
                        while (ips.Count > 0)
                        {
        {{(fingerprintSupport && fungeTypes.IFungeInstructionPointerLifecycle is not null ? """
                            NotifyInstructionPointerTerminated(ips.First!.Value.Id);
        """ : "")}}
                            ips.RemoveFirst();
                        }
                    }
                    return exitCode;
                }
        {{runtimeExecutionContext}}
            }
        }
        """);
    }
}
