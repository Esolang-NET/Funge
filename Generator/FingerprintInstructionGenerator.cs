using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Immutable;
using System.Text;

namespace Esolang.Funge.Generator;

/// <summary>
/// Generates the <c>IFingerprint.Instructions</c> dictionary for a
/// <c>sealed partial class</c> whose methods are declared with
/// <c>Esolang.Funge.FingerprintInstructionAttribute</c>. Method parameters
/// declare operands (parameter injection, in pop order); the attribute's
/// <c>Effects</c> declares side effects and <c>Description</c> the
/// human-readable instruction description. The generated dictionary bundles
/// each handler with a <c>FingerprintInstructionDescriptor</c> derived from
/// the signature, so no hand-written <c>FingerprintBuilder</c> registration
/// is needed and metadata cannot drift from the declaration. A public,
/// non-generic fingerprint class declaring a public constant <c>NAME</c>
/// also gets a generated assembly-level
/// <c>Esolang.Funge.FingerprintExportAttribute</c> declaration, so the
/// fingerprint participates in compile-time autoload discovery without a
/// hand-written catalog entry.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class FingerprintInstructionGenerator : IIncrementalGenerator
{
    const string AttributeMetadataName = "Esolang.Funge.FingerprintInstructionAttribute";
    internal const string ExportAttributeMetadataName = "Esolang.Funge.FingerprintExportAttribute";
    internal const string FingerprintInterfaceMetadataName = "Esolang.Funge.IFingerprint";

    // Built-in fingerprints performing filesystem, environment, or
    // network I/O; their generated export declaration carries
    // RequiresHostAccess so autoload's CreateSandboxSafe excludes
    // them, matching StandardFingerprints.CreateSandboxSafe. A
    // third-party fingerprint with one of these names is treated the
    // same; a host-access fingerprint under any other name declares
    // RequiresHostAccess in a hand-written export attribute instead
    // (a hand-written declaration suppresses the generated one).
    static readonly HashSet<string> HostAccessNames =
        ["DIRF", "EVAR", "FILE", "SOCK", "TURT"];

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var methods = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeMetadataName,
            static (node, _) => node is MethodDeclarationSyntax,
            static (ctx, _) => (Method: (IMethodSymbol)ctx.TargetSymbol,
                Syntax: (MethodDeclarationSyntax)ctx.TargetNode,
                Attribute: ctx.Attributes[0]));
        context.RegisterSourceOutput(
            methods.Collect().Combine(context.CompilationProvider),
            static (spc, input) => Emit(spc, input.Left, input.Right));
    }

    static void Emit(
        SourceProductionContext context,
        ImmutableArray<(IMethodSymbol Method, MethodDeclarationSyntax Syntax, AttributeData Attribute)> items,
        Compilation compilation)
    {
        // A newer generator paired with an Abstractions version
        // predating the cancellation-aware handler shape keeps
        // generating the token-less adapter instead of breaking the
        // consumer build; a method declaring a CancellationToken
        // parameter against such an Abstractions is FG0015, since
        // the token could not be forwarded.
        var hasCancellableHandler = compilation
            .GetTypeByMetadataName(
                "Esolang.Funge.FingerprintInstructionDefinition")
            ?.GetMembers("InvokeAsync")
            .OfType<IMethodSymbol>()
            .Any(static method => method.Parameters.Length == 2) ?? false;
        foreach (var group in items.GroupBy(static i => i.Method.ContainingType, SymbolEqualityComparer.Default))
            EmitType(context, (INamedTypeSymbol)group.Key!, [.. group], compilation,
                hasCancellableHandler);
    }

    static void EmitType(
        SourceProductionContext context,
        INamedTypeSymbol type,
        List<(IMethodSymbol Method, MethodDeclarationSyntax Syntax, AttributeData Attribute)> items,
        Compilation compilation,
        bool hasCancellableHandler)
    {
        var valid = true;
        if (type.ContainingType is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.FingerprintTypeNested, items[0].Syntax.GetLocation(), type.Name));
            valid = false;
        }
        if (type.TypeKind != TypeKind.Class || type.IsStatic
            || items[0].Syntax.Parent is TypeDeclarationSyntax parent
                && parent.Modifiers.Any(SyntaxKind.FileKeyword))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.FingerprintUnsupportedSignature,
                items[0].Syntax.GetLocation(), type.Name, "containing type must be a non-static, non-file class"));
            valid = false;
        }
        var isPartial = items[0].Syntax.Parent is TypeDeclarationSyntax declaration
            && declaration.Modifiers.Any(SyntaxKind.PartialKeyword);
        if (!isPartial)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.FingerprintTypeNotPartial, items[0].Syntax.GetLocation(), type.Name));
            valid = false;
        }

        var seen = new HashSet<char>();
        var entries = new List<string>();
        foreach (var (method, syntax, attribute) in items.OrderBy(static i => i.Method.Name, StringComparer.Ordinal))
        {
            var letter = attribute.ConstructorArguments.Length > 0
                && attribute.ConstructorArguments[0].Value is char c ? c : '\0';
            if (letter is < 'A' or > 'Z')
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.FingerprintInvalidLetter, syntax.GetLocation(), method.Name, letter));
                valid = false;
                continue;
            }
            if (!seen.Add(letter))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.FingerprintDuplicateLetter, syntax.GetLocation(), method.Name, letter));
                valid = false;
                continue;
            }
            var entry = BuildEntry(context, type, method, syntax, attribute, letter,
                hasCancellableHandler);
            if (entry is null)
                valid = false;
            else
                entries.Add(entry);
        }
        if (!valid)
            return;

        var ns = Identifiers.EscapeNamespace(type.ContainingNamespace);
        var accessibility = type.DeclaredAccessibility == Accessibility.Public ? "public" : "internal";
        var sealedModifier = type.IsSealed ? "sealed " : "";
        var sb = new StringBuilder();
        sb.AppendLine(MethodGenerator.CommentAutoGenerated);
        sb.AppendLine("#nullable enable");
        if (ns is not null)
            sb.AppendLine($"namespace {ns};");
        sb.AppendLine(MethodGenerator.GeneratedCodeAttributeSource);
        var typeParameters = type.TypeParameters.Length == 0
            ? ""
            : "<" + string.Join(", ", type.TypeParameters.Select(
                static t => Identifiers.Escape(t.Name))) + ">";
        // The backing field name is made fresh against the type's
        // own members, so a user member called __instructions does
        // not collide with the generated field.
        var takenNames = new HashSet<string> { type.Name };
        foreach (var typeParameter in type.TypeParameters)
            takenNames.Add(typeParameter.Name);
        for (var baseType = type; baseType is not null; baseType = baseType.BaseType)
            foreach (var member in baseType.GetMembers())
                takenNames.Add(member.Name);
        foreach (var constructor in type.InstanceConstructors)
            foreach (var parameter in constructor.Parameters)
                takenNames.Add(parameter.Name);
        var instructionsField = Identifiers.Fresh("__instructions", takenNames);
        sb.AppendLine($"{accessibility} {sealedModifier}partial class {Identifiers.Escape(type.Name)}{typeParameters}");
        sb.AppendLine("{");
        sb.AppendLine($"    global::System.Collections.Generic.IReadOnlyDictionary<char, global::Esolang.Funge.FingerprintInstructionDefinition>? {instructionsField};");
        sb.AppendLine("    /// <inheritdoc/>");
        sb.AppendLine("    public global::System.Collections.Generic.IReadOnlyDictionary<char, global::Esolang.Funge.FingerprintInstructionDefinition> Instructions");
        sb.AppendLine($"        => {instructionsField} ??= new global::System.Collections.Generic.Dictionary<char, global::Esolang.Funge.FingerprintInstructionDefinition>");
        sb.AppendLine("        {");
        foreach (var entry in entries)
            sb.AppendLine(entry);
        sb.AppendLine("        };");
        sb.AppendLine("}");
        // The hint name is a file name, not source: it must use the
        // raw (unescaped) namespace, since '@' is invalid in a
        // hint name and AddSource would throw.
        var rawNamespace = Identifiers.RawNamespace(type.ContainingNamespace);
        var hintName = (rawNamespace is null ? type.Name : rawNamespace + "." + type.Name)
            + (type.TypeParameters.Length == 0 ? "" : "`" + type.TypeParameters.Length)
            + ".FingerprintInstructions.g.cs";
        context.AddSource(hintName, sb.ToString());
        EmitExport(context, type, rawNamespace, compilation);
    }

    // Embeds the autoload catalog declaration for a fingerprint class
    // that can be constructed by an autoload consumer: public,
    // non-generic, implementing IFingerprint, with a public constant
    // NAME. Anything else (internal, generic, no NAME) is left to a
    // hand-written FingerprintExport attribute, which is also why an
    // existing hand-written declaration for the same type suppresses
    // the generated one instead of duplicating it.
    static void EmitExport(
        SourceProductionContext context,
        INamedTypeSymbol type,
        string? rawNamespace,
        Compilation compilation)
    {
        if (type.DeclaredAccessibility != Accessibility.Public
            || type.TypeParameters.Length != 0
            || !type.AllInterfaces.Any(static i =>
                i.ToDisplayString() == FingerprintInterfaceMetadataName))
            return;
        var name = type.GetMembers("NAME")
            .OfType<IFieldSymbol>()
            .FirstOrDefault(field => field.IsConst
                && field.DeclaredAccessibility == Accessibility.Public
                && SymbolEqualityComparer.Default.Equals(field.ContainingType, type)
                && field.Type.SpecialType == SpecialType.System_String
                && field.ConstantValue is string { Length: > 0 } constant
                && constant == constant.Trim())
            ?.ConstantValue as string;
        if (name is null)
            return;
        if (compilation.GetTypeByMetadataName(ExportAttributeMetadataName)
            is null)
            // A newer generator paired with an Abstractions version
            // predating FingerprintExportAttribute: skip the catalog
            // declaration instead of breaking the fingerprint build.
            return;
        var alreadyDeclared = compilation.Assembly.GetAttributes().Any(attribute =>
            attribute.AttributeClass?.ToDisplayString() == ExportAttributeMetadataName
            && attribute.ConstructorArguments.Length > 0
            && SymbolEqualityComparer.Default.Equals(
                attribute.ConstructorArguments[0].Value as INamedTypeSymbol, type));
        if (alreadyDeclared)
            return;
        var hostAccess = HostAccessNames.Contains(name)
            ? ", RequiresHostAccess = true"
            : string.Empty;
        var qualified = Identifiers.GlobalQualifier(type.ContainingNamespace)
            + Identifiers.Escape(type.Name);
        var source = string.Join("\n",
            MethodGenerator.CommentAutoGenerated,
            $"[assembly: global::{ExportAttributeMetadataName}(typeof({qualified}), {SymbolDisplay.FormatLiteral(name, quote: true)}{hostAccess})]",
            string.Empty);
        var hintName = (rawNamespace is null ? type.Name : rawNamespace + "." + type.Name)
            + ".FingerprintExport.g.cs";
        context.AddSource(hintName, source);
    }

    static string? BuildEntry(
        SourceProductionContext context,
        INamedTypeSymbol type,
        IMethodSymbol method,
        MethodDeclarationSyntax syntax,
        AttributeData attribute,
        char letter,
        bool hasCancellableHandler)
    {
        if (method.IsGenericMethod)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.FingerprintUnsupportedSignature,
                syntax.GetLocation(), method.Name, "generic method"));
            return null;
        }
        // Adapter lambda names, made fresh against the type's type
        // parameters: the qualified static handler call mentions
        // them (<ctx>), so a lambda parameter or local carrying the
        // same name would capture that mention. The generator
        // locals below carry the generated names themselves.
        // Generated declarations use explicit types, never var: a
        // type parameter named @var would capture the keyword.
        var takenNames = new HashSet<string>(
            type.TypeParameters.Select(static t => t.Name)) { type.Name };
        var ctx = Identifiers.Fresh("ctx", takenNames);
        var ct = Identifiers.Fresh("ct", takenNames);
        var hasCancellationToken = false;
        var __vector = Identifiers.Fresh("__vector", takenNames);
        var __stack = Identifiers.Fresh("__stack", takenNames);
        var __result = Identifiers.Fresh("__result", takenNames);
        var __Pop0gnirts = Identifiers.Fresh("__Pop0gnirts", takenNames);
        var __PopCounted = Identifiers.Fresh("__PopCounted", takenNames);
        var __PopWholeStack = Identifiers.Fresh("__PopWholeStack", takenNames);
        var __Push0gnirts = Identifiers.Fresh("__Push0gnirts", takenNames);
        var operands = new List<string>();
        var arguments = new List<string>();
        var pops = new List<string>();
        var needsVector = false;
        var needsStack = false;
        for (var i = 0; i < method.Parameters.Length; i++)
        {
            var parameter = method.Parameters[i];
            var typeName = parameter.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "");
            if (parameter.RefKind != RefKind.None)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.FingerprintUnsupportedSignature,
                    syntax.GetLocation(), method.Name, typeName + " (by-reference)"));
                return null;
            }
            if (parameter.Type.NullableAnnotation == NullableAnnotation.Annotated)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.FingerprintUnsupportedSignature,
                    syntax.GetLocation(), method.Name, typeName + "?"));
                return null;
            }
            var arg = Identifiers.Fresh($"__arg{i}", takenNames);
            switch (typeName)
            {
                case "int":
                    operands.Add("Cell");
                    pops.Add($"int {arg} = {ctx}.Pop();");
                    break;
                case "Esolang.Funge.VectorOperand":
                    operands.Add("Vector");
                    needsVector = true;
                    var vector = Identifiers.Fresh($"__v{i}", takenNames);
                    pops.Add($"(int X, int Y, int Z) {vector} = {__vector}.PopVector(); global::Esolang.Funge.VectorOperand {arg} = new({vector}.X, {vector}.Y, {vector}.Z);");
                    break;
                case "string":
                    operands.Add("String0");
                    pops.Add($"string {arg} = {__Pop0gnirts}({ctx});");
                    break;
                case "Esolang.Funge.CountedCells":
                    operands.Add("CountedCells");
                    pops.Add($"global::Esolang.Funge.CountedCells? {arg} = {__PopCounted}({ctx}); if ({arg} is null) {{ {ctx}.Reflect(); __EARLY_RETURN__ }}");
                    arg += ".Value";
                    break;
                case "Esolang.Funge.WholeStack":
                    operands.Add("WholeStack");
                    needsStack = true;
                    pops.Add($"global::Esolang.Funge.WholeStack {arg} = {__PopWholeStack}({ctx}, {__stack});");
                    break;
                case "Esolang.Funge.IFungeExecutionContext":
                    arg = ctx;
                    break;
                case "System.Threading.CancellationToken":
                    // Not an operand: the adapter passes the
                    // execution token the host dispatched with.
                    if (!hasCancellableHandler)
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.FingerprintUnsupportedSignature,
                            syntax.GetLocation(), method.Name,
                            typeName
                                + " (requires a newer Esolang.Funge.Abstractions)"));
                        return null;
                    }
                    if (hasCancellationToken)
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            DiagnosticDescriptors.FingerprintUnsupportedSignature,
                            syntax.GetLocation(), method.Name,
                            typeName + " (duplicate)"));
                        return null;
                    }
                    hasCancellationToken = true;
                    arg = ct;
                    break;
                default:
                    context.ReportDiagnostic(Diagnostic.Create(
                        DiagnosticDescriptors.FingerprintUnsupportedSignature,
                        syntax.GetLocation(), method.Name, typeName));
                    return null;
            }
            arguments.Add(arg);
        }

        var returnName = method.ReturnType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "");
        if (method.ReturnType.NullableAnnotation == NullableAnnotation.Annotated)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.FingerprintUnsupportedSignature,
                syntax.GetLocation(), method.Name, returnName + "?"));
            return null;
        }
        var isAsync = returnName == "System.Threading.Tasks.ValueTask";
        string? resultPush = returnName switch
        {
            "void" or "System.Threading.Tasks.ValueTask" => "",
            "int" => $"{ctx}.Push({__result});",
            "string" => $"{__Push0gnirts}({ctx}, {__result});",
            "Esolang.Funge.VectorOperand" =>
                $"{__vector}.PushVector({__result}.X, {__result}.Y, {__result}.Z);",
            _ => null,
        };
        if (resultPush is null)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.FingerprintUnsupportedSignature,
                syntax.GetLocation(), method.Name, returnName));
            return null;
        }

        if (returnName == "Esolang.Funge.VectorOperand")
            needsVector = true;
        var resultType = returnName switch
        {
            "int" => "int",
            "string" => "string",
            _ => "global::Esolang.Funge.VectorOperand",
        };
        var effects = 0;
        string? description = null;
        foreach (var named in attribute.NamedArguments)
        {
            if (named.Key == "Effects" && named.Value.Value is int value)
                effects = value;
            else if (named.Key == "Description" && named.Value.Value is string text)
                description = text;
        }
        if (string.IsNullOrWhiteSpace(description))
        {
            // Info only: a description is presentation metadata, so
            // custom fingerprints without one keep working; hosts
            // simply have nothing to show for the instruction.
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.FingerprintMissingDescription,
                syntax.GetLocation(), method.Name, letter));
            description = null;
        }

        var body = new StringBuilder();
        if (operands.Contains("String0"))
            body.Append($"static string {__Pop0gnirts}(global::Esolang.Funge.IFungeExecutionContext c) {{ global::System.Text.StringBuilder sb = new(); int ch; while ((ch = c.Pop()) != 0) sb.Insert(0, (char)ch); return sb.ToString(); }} ");
        if (operands.Contains("CountedCells"))
            body.Append($"static global::Esolang.Funge.CountedCells? {__PopCounted}(global::Esolang.Funge.IFungeExecutionContext c) {{ int n = c.Pop(); if (n < 0 || n > 1000000) return null; global::System.Collections.Generic.List<int> cells = new(); for (int i = 0; i < n; i++) cells.Add(c.Pop()); return new global::Esolang.Funge.CountedCells(cells); }} ");
        if (operands.Contains("WholeStack"))
            body.Append($"static global::Esolang.Funge.WholeStack {__PopWholeStack}(global::Esolang.Funge.IFungeExecutionContext c, global::Esolang.Funge.IFungeStackContext st) {{ global::System.Collections.Generic.List<int> cells = new(); while (st.StackDepth > 0) cells.Add(c.Pop()); return new global::Esolang.Funge.WholeStack(cells); }} ");
        if (returnName == "string")
            body.Append($"static void {__Push0gnirts}(global::Esolang.Funge.IFungeExecutionContext c, string v) {{ c.Push(0); for (int i = 0; i < v.Length; i++) c.Push(v[i]); }} ");
        if (needsVector)
            body.Append($"if ({ctx} is not global::Esolang.Funge.IFungeVectorContext {__vector}) {{ {ctx}.Reflect(); {(isAsync ? "return;" : "return default;")} }} ");
        if (needsStack)
            body.Append($"if ({ctx} is not global::Esolang.Funge.IFungeStackContext {__stack}) {{ {ctx}.Reflect(); {(isAsync ? "return;" : "return default;")} }} ");
        foreach (var pop in pops)
            body.Append(pop).Append(' ');
        // Qualify the handler call so it cannot be captured by the
        // adapter lambda's own names (ctx, __arg0, __vector, the
        // __Pop0gnirts local function, ...) when the handler happens
        // to carry one of those names, and escape keyword names.
        var typeParameters = type.TypeParameters.Length == 0
            ? ""
            : "<" + string.Join(", ", type.TypeParameters.Select(
                static t => Identifiers.Escape(t.Name))) + ">";
        var qualifier = method.IsStatic
            ? Identifiers.GlobalQualifier(type.ContainingNamespace)
                + Identifiers.Escape(type.Name) + typeParameters + "."
            : "this.";
        var call = $"{qualifier}{Identifiers.Escape(method.Name)}({string.Join(", ", arguments)})";
        if (resultPush.Length == 0)
            body.Append(isAsync ? $"await {call};" : $"{call};");
        else
            body.Append($"{resultType} {__result} = {call}; {resultPush}");

        var mayReflectSuffix = needsVector || needsStack || operands.Contains("CountedCells")
            ? " | global::Esolang.Funge.FingerprintEffects.MayReflect" : "";
        var bodyText = body.ToString().Replace("__EARLY_RETURN__", isAsync ? "return;" : "return default;");
        var operandList = string.Join(", ",
            operands.Select(static o => $"global::Esolang.Funge.FingerprintOperand.{o}"));
        var asyncModifier = isAsync ? "async " : "";
        var returnStatement = isAsync ? "" : " return default;";
        // Only pass the description argument when one is declared, so
        // generated code for description-less instructions keeps using
        // the original two-argument descriptor constructor.
        var descriptionArgument = description is null
            ? ""
            : ", " + SymbolDisplay.FormatLiteral(description, quote: true);
        var adapterParameters = hasCancellableHandler
            ? $"({ctx}, {ct})"
            : ctx;
        return $$"""
                    ['{{letter}}'] = new global::Esolang.Funge.FingerprintInstructionDefinition(
                        {{asyncModifier}}{{adapterParameters}} => { {{bodyText}}{{returnStatement}} },
                        new global::Esolang.Funge.FingerprintInstructionDescriptor(
                            new global::Esolang.Funge.FingerprintOperand[] { {{operandList}} },
                            (global::Esolang.Funge.FingerprintEffects)({{effects}}){{mayReflectSuffix}}{{descriptionArgument}})),
            """;
    }
}
