using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace SharpYaml.SourceGeneration;

[Generator]
public sealed class YamlSerializerContextGenerator : IIncrementalGenerator
{
    private const string GeneratedCodeTool = "SharpYaml.SourceGenerator";
    private static readonly string GeneratedCodeVersion = typeof(YamlSerializerContextGenerator).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";

    private static readonly DiagnosticDescriptor ContextMustBePartial = new(
        id: "SHARPYAML001",
        title: "Yaml serializer context must be partial",
        messageFormat: "Type '{0}' derives from SharpYaml.Serialization.YamlSerializerContext and must be declared partial to support source generation",
        category: "SharpYaml.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UnsupportedMemberType = new(
        id: "SHARPYAML002",
        title: "Unsupported member type",
        messageFormat: "Type '{0}' contains member '{1}' of unsupported type '{2}'. Use a supported scalar, collection, dictionary with a supported key, concrete generated type, or converter.",
        category: "SharpYaml.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UnsupportedExtensionDataMember = new(
        id: "SHARPYAML003",
        title: "Unsupported extension data member",
        messageFormat: "Type '{0}' contains extension data member '{1}' of unsupported type '{2}'. Extension data members must be 'IDictionary<string, object>', 'IDictionary<string, SharpYaml.Model.YamlNode>', or 'SharpYaml.Model.YamlMapping'.",
        category: "SharpYaml.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MultipleExtensionDataMembers = new(
        id: "SHARPYAML004",
        title: "Multiple extension data members",
        messageFormat: "Type '{0}' contains multiple extension data members. Only one member can be annotated with [YamlExtensionData] or [JsonExtensionData].",
        category: "SharpYaml.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidSourceGenerationOption = new(
        id: "SHARPYAML005",
        title: "Invalid source generation option",
        messageFormat: "Invalid source generation option on context '{0}': {1}",
        category: "SharpYaml.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidConverterType = new(
        id: "SHARPYAML006",
        title: "Invalid converter type",
        messageFormat: "Converter type '{0}' is invalid: {1}",
        category: "SharpYaml.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor JsonSerializableOnYamlSerializerContext = new(
        id: "SHARPYAML007",
        title: "JsonSerializable is not valid on YamlSerializerContext",
        messageFormat: "Context '{0}' uses [JsonSerializable] for '{1}'. Replace it with [YamlSerializable].",
        category: "SharpYaml.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidDerivedTypeMapping = new(
        id: "SHARPYAML020",
        title: "Invalid derived type mapping",
        messageFormat: "Type '{0}' is not assignable to base type '{1}' in [YamlDerivedTypeMapping]",
        category: "SharpYaml.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingYamlPolymorphicOnDerivedTypeMappingBase = new(
        id: "SHARPYAML021",
        title: "Derived type mapping base type has no polymorphic configuration",
        messageFormat: "Base type '{0}' in [YamlDerivedTypeMapping] has no [YamlPolymorphic] attribute; serializer-level defaults will be used",
        category: "SharpYaml.SourceGeneration",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private sealed class SourceGenerationOptionsModel
    {
        public bool? WriteIndented { get; set; }
        public int? IndentSize { get; set; }
        public bool? PropertyNameCaseInsensitive { get; set; }
        public string? DefaultIgnoreCondition { get; set; }
        public string? PropertyNamingPolicy { get; set; }
        public string? DictionaryKeyPolicy { get; set; }
        public string? MappingOrder { get; set; }
        public string? BlockSequenceMappingStyle { get; set; }
        public string? BlockSequenceSequenceStyle { get; set; }
        public string? Schema { get; set; }
        public bool? UseSchema { get; set; }
        public string? UnmappedMemberHandling { get; set; }
        public string? PreferredObjectCreationHandling { get; set; }
        public int? GenerationMode { get; set; }
        public string? DuplicateKeyHandling { get; set; }
        public bool? UnsafeAllowDeserializeFromTagTypeName { get; set; }
        public string? ReferenceHandling { get; set; }
        public string? SourceName { get; set; }
        public bool? PreferPlainStyle { get; set; }
        public bool? PreferQuotedForAmbiguousScalars { get; set; }
        public bool? AllowColonInPlainKeys { get; set; }
        public string? DiscriminatorStyle { get; set; }
        public string? TypeDiscriminatorPropertyName { get; set; }
        public string? UnknownDerivedTypeHandling { get; set; }
        public ImmutableArray<ITypeSymbol> ConverterTypes { get; set; } = ImmutableArray<ITypeSymbol>.Empty;

        public void ApplyFrom(SourceGenerationOptionsModel other)
        {
            if (other.WriteIndented.HasValue) WriteIndented = other.WriteIndented;
            if (other.IndentSize.HasValue) IndentSize = other.IndentSize;
            if (other.PropertyNameCaseInsensitive.HasValue) PropertyNameCaseInsensitive = other.PropertyNameCaseInsensitive;
            if (!string.IsNullOrEmpty(other.DefaultIgnoreCondition)) DefaultIgnoreCondition = other.DefaultIgnoreCondition;
            if (!string.IsNullOrEmpty(other.PropertyNamingPolicy)) PropertyNamingPolicy = other.PropertyNamingPolicy;
            if (!string.IsNullOrEmpty(other.DictionaryKeyPolicy)) DictionaryKeyPolicy = other.DictionaryKeyPolicy;
            if (!string.IsNullOrEmpty(other.MappingOrder)) MappingOrder = other.MappingOrder;
            if (!string.IsNullOrEmpty(other.BlockSequenceMappingStyle)) BlockSequenceMappingStyle = other.BlockSequenceMappingStyle;
            if (!string.IsNullOrEmpty(other.BlockSequenceSequenceStyle)) BlockSequenceSequenceStyle = other.BlockSequenceSequenceStyle;
            if (!string.IsNullOrEmpty(other.Schema)) Schema = other.Schema;
            if (other.UseSchema.HasValue) UseSchema = other.UseSchema;
            if (!string.IsNullOrEmpty(other.UnmappedMemberHandling)) UnmappedMemberHandling = other.UnmappedMemberHandling;
            if (!string.IsNullOrEmpty(other.PreferredObjectCreationHandling)) PreferredObjectCreationHandling = other.PreferredObjectCreationHandling;
            if (other.GenerationMode.HasValue) GenerationMode = other.GenerationMode;
            if (!string.IsNullOrEmpty(other.DuplicateKeyHandling)) DuplicateKeyHandling = other.DuplicateKeyHandling;
            if (other.UnsafeAllowDeserializeFromTagTypeName.HasValue) UnsafeAllowDeserializeFromTagTypeName = other.UnsafeAllowDeserializeFromTagTypeName;
            if (!string.IsNullOrEmpty(other.ReferenceHandling)) ReferenceHandling = other.ReferenceHandling;
            if (other.SourceName is not null) SourceName = other.SourceName;
            if (other.PreferPlainStyle.HasValue) PreferPlainStyle = other.PreferPlainStyle;
            if (other.PreferQuotedForAmbiguousScalars.HasValue) PreferQuotedForAmbiguousScalars = other.PreferQuotedForAmbiguousScalars;
            if (other.AllowColonInPlainKeys.HasValue) AllowColonInPlainKeys = other.AllowColonInPlainKeys;
            if (!string.IsNullOrEmpty(other.DiscriminatorStyle)) DiscriminatorStyle = other.DiscriminatorStyle;
            if (other.TypeDiscriminatorPropertyName is not null) TypeDiscriminatorPropertyName = other.TypeDiscriminatorPropertyName;
            if (!string.IsNullOrEmpty(other.UnknownDerivedTypeHandling)) UnknownDerivedTypeHandling = other.UnknownDerivedTypeHandling;
            if (!other.ConverterTypes.IsDefaultOrEmpty) ConverterTypes = other.ConverterTypes;
        }
    }

    private sealed class ContextModel
    {
        public ContextModel(
            INamedTypeSymbol contextSymbol,
            string namespaceName,
            string typeName,
            ImmutableArray<SerializableTypeModel> serializableTypes,
            ImmutableArray<DerivedTypeMappingModel> derivedTypeMappings,
            ImmutableArray<LegacyJsonSerializableUsageModel> legacyJsonSerializableUsages,
            SourceGenerationOptionsModel sourceGenerationOptions,
            bool isValid)
        {
            ContextSymbol = contextSymbol;
            NamespaceName = namespaceName;
            TypeName = typeName;
            SerializableTypes = serializableTypes;
            DerivedTypeMappings = derivedTypeMappings;
            LegacyJsonSerializableUsages = legacyJsonSerializableUsages;
            SourceGenerationOptions = sourceGenerationOptions;
            IsValid = isValid;
        }

        public INamedTypeSymbol ContextSymbol { get; }
        public string NamespaceName { get; }
        public string TypeName { get; }
        public ImmutableArray<SerializableTypeModel> SerializableTypes { get; }
        public ImmutableArray<DerivedTypeMappingModel> DerivedTypeMappings { get; }
        public ImmutableArray<LegacyJsonSerializableUsageModel> LegacyJsonSerializableUsages { get; }
        public SourceGenerationOptionsModel SourceGenerationOptions { get; }
        public bool IsValid { get; }
    }

    private sealed class SerializableTypeModel
    {
        public SerializableTypeModel(ITypeSymbol typeSymbol, string? typeInfoPropertyName)
        {
            TypeSymbol = typeSymbol;
            TypeInfoPropertyName = typeInfoPropertyName;
        }

        public ITypeSymbol TypeSymbol { get; }
        public string? TypeInfoPropertyName { get; }
    }

    private sealed class DerivedTypeMappingModel
    {
        public DerivedTypeMappingModel(
            ITypeSymbol baseType,
            ITypeSymbol derivedType,
            string? discriminator,
            string? tag,
            Location? location)
        {
            BaseType = baseType;
            DerivedType = derivedType;
            Discriminator = discriminator;
            Tag = tag;
            Location = location;
        }

        public ITypeSymbol BaseType { get; }

        public ITypeSymbol DerivedType { get; }

        public string? Discriminator { get; }

        public string? Tag { get; }

        public Location? Location { get; }
    }

    private sealed class LegacyJsonSerializableUsageModel
    {
        public LegacyJsonSerializableUsageModel(Location? location, ITypeSymbol typeSymbol)
        {
            Location = location;
            TypeSymbol = typeSymbol;
        }

        public Location? Location { get; }
        public ITypeSymbol TypeSymbol { get; }
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var candidateContexts = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax classDeclaration && classDeclaration.AttributeLists.Count > 0,
                static (syntaxContext, _) => TryCreateContextModel(syntaxContext))
            .Where(static model => model is not null)
            .Select(static (model, _) => model!);

        var compilationAndModels = context.CompilationProvider.Combine(candidateContexts.Collect());
        context.RegisterSourceOutput(compilationAndModels, static (spc, input) =>
        {
            var compilation = input.Left;
            var models = input.Right;

            var byMetadataName = new Dictionary<string, ContextModel>(models.Length, StringComparer.Ordinal);
            foreach (var model in models)
            {
                byMetadataName[model.ContextSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)] = model;
            }

            foreach (var model in byMetadataName.Values)
            {
                EmitContext(spc, compilation, model);
            }
        });
    }

    private static ContextModel? TryCreateContextModel(GeneratorSyntaxContext syntaxContext)
    {
        if (syntaxContext.Node is not ClassDeclarationSyntax classDeclaration)
        {
            return null;
        }

        if (syntaxContext.SemanticModel.GetDeclaredSymbol(classDeclaration) is not INamedTypeSymbol classSymbol)
        {
            return null;
        }

        if (!DerivesFromYamlSerializerContext(classSymbol))
        {
            return null;
        }

        var serializableTypes = ImmutableArray.CreateBuilder<SerializableTypeModel>();
        var derivedTypeMappings = ImmutableArray.CreateBuilder<DerivedTypeMappingModel>();
        var legacyJsonSerializableUsages = ImmutableArray.CreateBuilder<LegacyJsonSerializableUsageModel>();
        var jsonSourceGenerationOptions = new SourceGenerationOptionsModel();
        var yamlSourceGenerationOptions = new SourceGenerationOptionsModel();
        foreach (var attribute in classSymbol.GetAttributes())
        {
            if (TryCreateSerializableTypeModel(attribute, out var serializableType))
            {
                serializableTypes.Add(serializableType);
                if (IsJsonSerializableAttribute(attribute))
                {
                    legacyJsonSerializableUsages.Add(new LegacyJsonSerializableUsageModel(
                        attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation(),
                        serializableType.TypeSymbol));
                }
                continue;
            }

            if (TryCreateDerivedTypeMappingModel(attribute, out var derivedTypeMapping))
            {
                derivedTypeMappings.Add(derivedTypeMapping);
                continue;
            }

            if (IsJsonSourceGenerationOptionsAttribute(attribute))
            {
                ApplyJsonSourceGenerationOptionsAttribute(attribute, jsonSourceGenerationOptions);
                continue;
            }

            if (IsYamlSourceGenerationOptionsAttribute(attribute))
            {
                ApplyYamlSourceGenerationOptionsAttribute(attribute, yamlSourceGenerationOptions);
            }
        }

        if (serializableTypes.Count == 0)
        {
            return null;
        }

        var sourceGenerationOptions = new SourceGenerationOptionsModel();
        sourceGenerationOptions.ApplyFrom(jsonSourceGenerationOptions);
        sourceGenerationOptions.ApplyFrom(yamlSourceGenerationOptions);

        var isPartial = classDeclaration.Modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.PartialKeyword));
        var containingNamespace = classSymbol.ContainingNamespace;
        var namespaceName = containingNamespace is { IsGlobalNamespace: false } ? containingNamespace.ToDisplayString() : string.Empty;
        var typeName = classSymbol.Name;

        return new ContextModel(
            classSymbol,
            namespaceName,
            typeName,
            serializableTypes.ToImmutable(),
            derivedTypeMappings.ToImmutable(),
            legacyJsonSerializableUsages.ToImmutable(),
            sourceGenerationOptions,
            isValid: isPartial);
    }

    private static void EmitContext(SourceProductionContext context, Compilation compilation, ContextModel model)
    {
        if (!model.IsValid)
        {
            context.ReportDiagnostic(Diagnostic.Create(ContextMustBePartial, model.ContextSymbol.Locations.FirstOrDefault(), model.ContextSymbol.ToDisplayString()));
            return;
        }

        for (var i = 0; i < model.LegacyJsonSerializableUsages.Length; i++)
        {
            var usage = model.LegacyJsonSerializableUsages[i];
            context.ReportDiagnostic(Diagnostic.Create(
                JsonSerializableOnYamlSerializerContext,
                usage.Location ?? model.ContextSymbol.Locations.FirstOrDefault(),
                model.ContextSymbol.ToDisplayString(),
                usage.TypeSymbol.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }

        var derivedTypeMappings = ValidateDerivedTypeMappings(context, model);
        var resolvedTypes = ExpandSerializableTypes(
            model.SerializableTypes.Select(static item => item.TypeSymbol).ToImmutableArray(),
            derivedTypeMappings,
            model.SourceGenerationOptions,
            compilation);

        var indexByType = new Dictionary<ITypeSymbol, int>(resolvedTypes.Length, SymbolEqualityComparer.Default);
        for (var i = 0; i < resolvedTypes.Length; i++)
        {
            indexByType[resolvedTypes[i]] = i;
        }

        ValidateSourceGenerationOptions(context, compilation, model);

        // Validate that member types are generated as well (or are known scalars).
        for (var i = 0; i < resolvedTypes.Length; i++)
        {
            if (resolvedTypes[i] is not INamedTypeSymbol named || (named.TypeKind != TypeKind.Class && named.TypeKind != TypeKind.Struct))
            {
                continue;
            }

            if (IsYamlNodeType(named))
            {
                continue;
            }

            var extensionDataMembers = GetExtensionDataMembers(named);
            if (extensionDataMembers.Length > 1)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    MultipleExtensionDataMembers,
                    named.Locations.FirstOrDefault(),
                    named.ToDisplayString()));
            }

            ISymbol? extensionDataMember = extensionDataMembers.Length == 1 ? extensionDataMembers[0] : null;
            if (extensionDataMember is not null)
            {
                var extensionType = GetMemberType(extensionDataMember);
                if (extensionType is null || !IsSupportedExtensionDataMemberType(extensionType))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        UnsupportedExtensionDataMember,
                        extensionDataMember.Locations.FirstOrDefault(),
                        named.ToDisplayString(),
                        extensionDataMember.Name,
                        extensionType?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) ?? "<unknown>"));
                }
            }

            foreach (var member in GetSerializableMembers(named))
            {
                if (extensionDataMember is not null && SymbolEqualityComparer.Default.Equals(member, extensionDataMember))
                {
                    continue;
                }

                var memberType = GetMemberType(member);
                if (memberType is null)
                {
                    continue;
                }

                if (IsKnownScalar(memberType) || IsYamlNodeType(memberType) || IsUntypedObject(memberType))
                {
                    continue;
                }

                // Skip if the member itself has [YamlConverter(typeof(...))] — the converter handles serialization.
                if (GetYamlConverterAttributeTypeName(member) is not null)
                {
                    continue;
                }

                // Skip if the member type is handled by a converter (type-level attribute or context-level converter).
                if (IsTypeHandledByConverter(memberType, model.SourceGenerationOptions.ConverterTypes, compilation))
                {
                    continue;
                }

                if (TryGetArrayElementType(memberType, out var arrayElementType) ||
                    TryGetSequenceElementType(memberType, out arrayElementType, out _))
                {
                    if (IsKnownScalar(arrayElementType) || IsYamlNodeType(arrayElementType) || IsUntypedObject(arrayElementType) || indexByType.ContainsKey(arrayElementType) ||
                        IsTypeHandledByConverter(arrayElementType, model.SourceGenerationOptions.ConverterTypes, compilation))
                    {
                        continue;
                    }

                    context.ReportDiagnostic(Diagnostic.Create(
                        UnsupportedMemberType,
                        member.Locations.FirstOrDefault(),
                        named.ToDisplayString(),
                        member.Name,
                        arrayElementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));
                    continue;
                }

                if (TryGetDictionaryTypes(memberType, out var dictionaryKeyType, out var dictionaryValueType, out _))
                {
                    if (!IsSupportedDictionaryKeyType(dictionaryKeyType))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            UnsupportedMemberType,
                            member.Locations.FirstOrDefault(),
                            named.ToDisplayString(),
                            member.Name,
                            memberType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));
                        continue;
                    }

                    if (IsKnownScalar(dictionaryValueType) || IsYamlNodeType(dictionaryValueType) || IsUntypedObject(dictionaryValueType) || indexByType.ContainsKey(dictionaryValueType) ||
                        IsTypeHandledByConverter(dictionaryValueType, model.SourceGenerationOptions.ConverterTypes, compilation))
                    {
                        continue;
                    }

                    context.ReportDiagnostic(Diagnostic.Create(
                        UnsupportedMemberType,
                        member.Locations.FirstOrDefault(),
                        named.ToDisplayString(),
                        member.Name,
                        dictionaryValueType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));
                    continue;
                }

                if (!indexByType.ContainsKey(memberType))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        UnsupportedMemberType,
                        member.Locations.FirstOrDefault(),
                        named.ToDisplayString(),
                        member.Name,
                        memberType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));
                }
            }
        }

        var source = GenerateContextSource(model, derivedTypeMappings, resolvedTypes, indexByType);
        context.AddSource($"{model.TypeName}.g.cs", SourceText.From(source, Encoding.UTF8));
    }

    private static void ValidateSourceGenerationOptions(SourceProductionContext context, Compilation compilation, ContextModel model)
    {
        var location = model.ContextSymbol.Locations.FirstOrDefault();
        var options = model.SourceGenerationOptions;

        if (options.IndentSize is < 1)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                InvalidSourceGenerationOption,
                location,
                model.ContextSymbol.ToDisplayString(),
                $"{nameof(options.IndentSize)} must be at least 1."));
        }

        if (string.Equals(options.DiscriminatorStyle, "Unspecified", StringComparison.Ordinal))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                InvalidSourceGenerationOption,
                location,
                model.ContextSymbol.ToDisplayString(),
                $"{nameof(options.DiscriminatorStyle)} cannot be Unspecified."));
        }

        if (options.ConverterTypes.IsDefaultOrEmpty)
        {
            return;
        }

        var yamlConverterSymbol = compilation.GetTypeByMetadataName("SharpYaml.Serialization.YamlConverter");
        if (yamlConverterSymbol is null)
        {
            return;
        }

        for (var i = 0; i < options.ConverterTypes.Length; i++)
        {
            var converterType = options.ConverterTypes[i];
            if (converterType is not INamedTypeSymbol named)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    InvalidConverterType,
                    location,
                    converterType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    "Converter types must be named types."));
                continue;
            }

            if (named.TypeKind != TypeKind.Class && named.TypeKind != TypeKind.Struct)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    InvalidConverterType,
                    location,
                    named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    "Converter types must be classes or structs."));
                continue;
            }

            if (named.IsAbstract)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    InvalidConverterType,
                    location,
                    named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    "Converter types cannot be abstract."));
                continue;
            }

            if (named.IsUnboundGenericType || named.TypeArguments.Any(static arg => arg.TypeKind == TypeKind.TypeParameter))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    InvalidConverterType,
                    location,
                    named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    "Converter types cannot be open generic types."));
                continue;
            }

            if (named.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    InvalidConverterType,
                    location,
                    named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    "Converter types must be accessible to the generated context (public or internal)."));
                continue;
            }

            if (!DerivesFrom(named, yamlConverterSymbol))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    InvalidConverterType,
                    location,
                    named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    $"Converter types must derive from '{yamlConverterSymbol.ToDisplayString()}'."));
                continue;
            }

            if (!named.InstanceConstructors.Any(static ctor => ctor.Parameters.Length == 0 && ctor.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    InvalidConverterType,
                    location,
                    named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    "Converter types must provide a public or internal parameterless constructor."));
            }
        }
    }

    private static bool DerivesFrom(INamedTypeSymbol symbol, INamedTypeSymbol baseType)
    {
        for (var current = symbol; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
            {
                return true;
            }
        }

        return false;
    }

    private static ImmutableArray<ITypeSymbol> ExpandSerializableTypes(
        ImmutableArray<ITypeSymbol> roots,
        ImmutableArray<DerivedTypeMappingModel> contextMappings,
        SourceGenerationOptionsModel sourceGenerationOptions,
        Compilation compilation)
    {
        // Always include explicitly declared root types. Additionally include polymorphic derived types and
        // statically discoverable member/element/value types so generated serializers can call into their
        // serializers without requiring explicit roots.
        var builder = ImmutableArray.CreateBuilder<ITypeSymbol>();
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        var queue = new Queue<ITypeSymbol>();

        for (var i = 0; i < roots.Length; i++)
        {
            var root = roots[i];
            if (seen.Add(root))
            {
                builder.Add(root);
                queue.Enqueue(root);
            }
        }

        for (var i = 0; i < contextMappings.Length; i++)
        {
            var mapping = contextMappings[i];
            if (seen.Add(mapping.BaseType))
            {
                builder.Add(mapping.BaseType);
                queue.Enqueue(mapping.BaseType);
            }

            if (seen.Add(mapping.DerivedType))
            {
                builder.Add(mapping.DerivedType);
                queue.Enqueue(mapping.DerivedType);
            }
        }

        while (queue.Count != 0)
        {
            var type = queue.Dequeue();

            foreach (var dependency in GetTransitiveSerializableDependencies(type, contextMappings, sourceGenerationOptions, compilation))
            {
                if (seen.Add(dependency))
                {
                    builder.Add(dependency);
                    queue.Enqueue(dependency);
                }
            }

            if (type is not INamedTypeSymbol named)
            {
                continue;
            }

            foreach (var derived in GetPolymorphicDerivedTypes(named, contextMappings))
            {
                if (seen.Add(derived))
                {
                    builder.Add(derived);
                    queue.Enqueue(derived);
                }
            }
        }

        return builder.ToImmutable();
    }

    private static IEnumerable<ITypeSymbol> GetTransitiveSerializableDependencies(
        ITypeSymbol type,
        ImmutableArray<DerivedTypeMappingModel> contextMappings,
        SourceGenerationOptionsModel sourceGenerationOptions,
        Compilation compilation)
    {
        if (TryGetArrayElementType(type, out var arrayElementType))
        {
            if (ShouldGenerateTransitiveType(arrayElementType, contextMappings, sourceGenerationOptions, compilation))
            {
                yield return arrayElementType;
            }

            yield break;
        }

        if (TryGetSequenceElementType(type, out var sequenceElementType, out _))
        {
            if (ShouldGenerateTransitiveType(sequenceElementType, contextMappings, sourceGenerationOptions, compilation))
            {
                yield return sequenceElementType;
            }

            yield break;
        }

        if (TryGetDictionaryTypes(type, out var dictionaryKeyType, out var dictionaryValueType, out _))
        {
            if (ShouldGenerateTransitiveType(dictionaryKeyType, contextMappings, sourceGenerationOptions, compilation))
            {
                yield return dictionaryKeyType;
            }
            if (IsSupportedDictionaryKeyType(dictionaryKeyType) &&
                ShouldGenerateTransitiveType(dictionaryValueType, contextMappings, sourceGenerationOptions, compilation))
            {
                yield return dictionaryValueType;
            }

            yield break;
        }

        if (type is not INamedTypeSymbol named ||
            (named.TypeKind != TypeKind.Class && named.TypeKind != TypeKind.Struct) ||
            IsYamlNodeType(named))
        {
            yield break;
        }

        var extensionDataMembers = GetExtensionDataMembers(named);
        foreach (var member in GetSerializableMembers(named))
        {
            if (extensionDataMembers.Any(extensionDataMember => SymbolEqualityComparer.Default.Equals(member, extensionDataMember)))
            {
                continue;
            }

            if (GetYamlConverterAttributeTypeName(member) is not null)
            {
                continue;
            }

            var memberType = GetMemberType(member);
            if (memberType is null)
            {
                continue;
            }

            var objectCreationHandling = GetObjectCreationHandling(member)
                ?? TryGetJsonObjectCreationHandlingOverride(named)
                ?? GetPreferredObjectCreationHandling(sourceGenerationOptions);
            if (objectCreationHandling != "Replace"
                && TryGetDictionaryTypes(memberType, out var keyType, out _, out var dictionaryKind)
                && dictionaryKind != DictionaryKind.IReadOnlyDictionary
                && IsSupportedDictionaryKeyType(keyType)
                && !IsTypeHandledByConverter(memberType, sourceGenerationOptions.ConverterTypes, compilation))
            {
                // Populate shares the dictionary's generated reader with an existing instance.
                yield return memberType;
            }

            foreach (var dependency in GetTransitiveSerializableMemberDependencies(memberType, contextMappings, sourceGenerationOptions, compilation))
            {
                yield return dependency;
            }
        }
    }

    private static IEnumerable<ITypeSymbol> GetTransitiveSerializableMemberDependencies(
        ITypeSymbol memberType,
        ImmutableArray<DerivedTypeMappingModel> contextMappings,
        SourceGenerationOptionsModel sourceGenerationOptions,
        Compilation compilation)
    {
        if (TryGetArrayElementType(memberType, out var arrayElementType))
        {
            if (ShouldGenerateTransitiveType(arrayElementType, contextMappings, sourceGenerationOptions, compilation))
            {
                yield return arrayElementType;
            }

            yield break;
        }

        if (TryGetSequenceElementType(memberType, out var sequenceElementType, out _))
        {
            if (ShouldGenerateTransitiveType(sequenceElementType, contextMappings, sourceGenerationOptions, compilation))
            {
                yield return sequenceElementType;
            }

            yield break;
        }

        if (TryGetDictionaryTypes(memberType, out var dictionaryKeyType, out var dictionaryValueType, out _))
        {
            if (ShouldGenerateTransitiveType(dictionaryKeyType, contextMappings, sourceGenerationOptions, compilation))
            {
                yield return dictionaryKeyType;
            }
            if (IsSupportedDictionaryKeyType(dictionaryKeyType) &&
                ShouldGenerateTransitiveType(dictionaryValueType, contextMappings, sourceGenerationOptions, compilation))
            {
                yield return dictionaryValueType;
            }

            yield break;
        }

        if (ShouldGenerateTransitiveType(memberType, contextMappings, sourceGenerationOptions, compilation))
        {
            yield return memberType;
        }
    }

    private static bool ShouldGenerateTransitiveType(
        ITypeSymbol type,
        ImmutableArray<DerivedTypeMappingModel> contextMappings,
        SourceGenerationOptionsModel sourceGenerationOptions,
        Compilation compilation)
    {
        if (IsKnownScalar(type) ||
            IsYamlNodeType(type) ||
            IsUntypedObject(type) ||
            IsTypeHandledByConverter(type, sourceGenerationOptions.ConverterTypes, compilation))
        {
            return false;
        }

        if (type is IArrayTypeSymbol)
        {
            return true;
        }

        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        if (named.TypeKind == TypeKind.Interface)
        {
            return TryGetPolymorphismInfo(named, contextMappings, out var polymorphism) &&
                polymorphism.DerivedTypes.Length != 0;
        }

        if (named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ||
            named.SpecialType == SpecialType.System_Object ||
            named.TypeKind is TypeKind.Delegate or TypeKind.TypeParameter ||
            named.IsUnboundGenericType ||
            named.TypeArguments.Any(static typeArgument => typeArgument.TypeKind == TypeKind.TypeParameter))
        {
            return false;
        }

        return named.TypeKind is TypeKind.Class or TypeKind.Struct or TypeKind.Enum;
    }

    // Member readers shared across one context. They are collected while the context is emitted and written at its end.
    // Source generation runs the emitter synchronously on one thread, so a thread-static avoids threading a registry through every emitter.
    [ThreadStatic]
    private static MemberReaderRegistry? s_memberReaders;

    private static string GenerateContextSource(
        ContextModel model,
        ImmutableArray<DerivedTypeMappingModel> derivedTypeMappings,
        ImmutableArray<ITypeSymbol> types,
        Dictionary<ITypeSymbol, int> indexByType)
    {
        s_memberReaders = new MemberReaderRegistry();
        try
        {
            return GenerateContextSourceCore(model, derivedTypeMappings, types, indexByType);
        }
        finally
        {
            s_memberReaders = null;
        }
    }

    private static string GenerateContextSourceCore(
        ContextModel model,
        ImmutableArray<DerivedTypeMappingModel> derivedTypeMappings,
        ImmutableArray<ITypeSymbol> types,
        Dictionary<ITypeSymbol, int> indexByType)
    {
        var builder = new StringBuilder();
        var propertyNamingPolicy = ResolveJsonNamingPolicy(model.SourceGenerationOptions.PropertyNamingPolicy);
        var runtimeCustomConverterTypes = CollectRuntimeCustomConverterTypes(types);
        builder.AppendLine("// <auto-generated/>");
        builder.AppendLine("#pragma warning disable");
        builder.AppendLine("#nullable enable annotations");
        builder.AppendLine();
        builder.AppendLine("using System.Collections.Frozen;");
        builder.AppendLine("using System;");
        builder.AppendLine();

        if (!string.IsNullOrEmpty(model.NamespaceName))
        {
            builder.Append("namespace ").Append(model.NamespaceName).AppendLine(";");
            builder.AppendLine();
        }

        AppendGeneratedTypeAttributes(builder, string.Empty);
        builder.Append("partial class ").Append(model.TypeName).AppendLine();
        builder.AppendLine("{");
        EmitSourceGenerationConverterFields(builder, model.SourceGenerationOptions);
        EmitRuntimeCustomConverterHelpers(builder, model.SourceGenerationOptions, runtimeCustomConverterTypes);
        builder.AppendLine();
        if (!model.ContextSymbol.InstanceConstructors.Any(static ctor => ctor.Parameters.Length == 0 && !ctor.IsImplicitlyDeclared))
        {
            builder.Append("    public ").Append(model.TypeName).AppendLine("() : base() { }");
            builder.AppendLine();
        }

        builder.Append("    private ").Append(model.TypeName).AppendLine("(global::SharpYaml.YamlSerializerOptions options, bool isDefault) : base(options)");
        builder.AppendLine("    {");
        builder.AppendLine("        _runtimeConverters = new RuntimeCustomConverterCache(Options);");
        builder.AppendLine("    }");
        builder.AppendLine();
        builder.AppendLine("    private RuntimeCustomConverterCache? _runtimeConverters;");
        builder.AppendLine("    private RuntimeCustomConverterCache RuntimeConverters => _runtimeConverters ??= new RuntimeCustomConverterCache(Options);");
        builder.AppendLine();
        builder.AppendLine("    private static global::SharpYaml.YamlSerializerOptions CreateDefaultOptions()");
        builder.AppendLine("    {");
        builder.AppendLine("        return new global::SharpYaml.YamlSerializerOptions");
        builder.AppendLine("        {");
        AppendOptionAssignments(builder, model.SourceGenerationOptions);
        builder.AppendLine("        };");
        builder.AppendLine("    }");
        builder.AppendLine();
        var typeInfoPropertyNames = CreateTypeInfoPropertyNames(model, types);

        for (var index = 0; index < types.Length; index++)
        {
            var serializableType = types[index].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append("    private global::SharpYaml.YamlTypeInfo<").Append(serializableType).Append(">? _typeInfo").Append(index).AppendLine(";");
        }

        builder.AppendLine();
        builder.AppendLine("    private static readonly global::System.Collections.Frozen.FrozenDictionary<global::System.Type, int> s_typeIndexByType =");
        builder.Append("        new global::System.Collections.Generic.Dictionary<global::System.Type, int>(").Append(types.Length).AppendLine(")");
        builder.AppendLine("        {");
        for (var index = 0; index < types.Length; index++)
        {
            var serializableType = types[index].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append("            [typeof(").Append(serializableType).Append(")] = ").Append(index).AppendLine(",");
        }
        builder.AppendLine("        }.ToFrozenDictionary();");
        builder.AppendLine();
        // Static fields initialize in declaration order: Default comes after the tables because its constructor runs
        // the converter factories of its options, which may ask this context for type metadata.
        builder.Append("    public static ").Append(model.TypeName).AppendLine(" Default { get; } = new(CreateDefaultOptions(), isDefault: true);");
        builder.AppendLine();
        builder.AppendLine("    public override global::SharpYaml.YamlTypeInfo? GetTypeInfo(global::System.Type type, global::SharpYaml.YamlSerializerOptions options)");
        builder.AppendLine("    {");
        builder.AppendLine("        if (!s_typeIndexByType.TryGetValue(type, out var index))");
        builder.AppendLine("        {");
        builder.AppendLine("            return null;");
        builder.AppendLine("        }");
        builder.AppendLine();
        builder.AppendLine("        if (!global::System.Object.ReferenceEquals(options, Options))");
        builder.AppendLine("        {");
        builder.AppendLine("            if (!global::System.Object.ReferenceEquals(options.TypeInfoResolver, this))");
        builder.AppendLine("            {");
        builder.AppendLine("                throw new global::System.InvalidOperationException(");
        builder.AppendLine("                    $\"The provided {nameof(global::SharpYaml.YamlSerializerOptions)} instance does not match the options associated with the context '{GetType()}'. \" +");
        builder.AppendLine("                    $\"Use the overloads that accept a {nameof(global::SharpYaml.Serialization.YamlSerializerContext)} or a {nameof(global::SharpYaml.YamlTypeInfo)} directly.\");");
        builder.AppendLine("            }");
        builder.AppendLine();
        builder.AppendLine("            var runtimeConverters = new RuntimeCustomConverterCache(options);");
        builder.AppendLine("            return index switch");
        builder.AppendLine("            {");
        for (var index = 0; index < types.Length; index++)
        {
            builder.Append("                ").Append(index).Append(" => new GeneratedTypeInfo").Append(index)
                .Append(types[index].SpecialType == SpecialType.System_Object ? "<object>" : "").AppendLine("(options, runtimeConverters),");
        }
        builder.AppendLine("                _ => null,");
        builder.AppendLine("            };");
        builder.AppendLine("        }");
        builder.AppendLine();
        builder.AppendLine("        return index switch");
        builder.AppendLine("        {");
        for (var index = 0; index < types.Length; index++)
        {
            builder.Append("            ").Append(index).Append(" => ").Append(typeInfoPropertyNames[index]).AppendLine(",");
        }
        builder.AppendLine("            _ => null,");
        builder.AppendLine("        };");
        builder.AppendLine("    }");
        builder.AppendLine();
        for (var index = 0; index < types.Length; index++)
        {
            var serializableType = types[index].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var propertyName = typeInfoPropertyNames[index];
            // Keep the override generic until construction: directly deriving from YamlTypeInfo<object>
            // makes its typed Write and its object bridge indistinguishable to the C# override binder.
            var isObject = types[index].SpecialType == SpecialType.System_Object;
            var implementationType = isObject ? "T" : serializableType;
            builder.Append("    public global::SharpYaml.YamlTypeInfo<").Append(serializableType).Append("> ").Append(propertyName).AppendLine();
            builder.AppendLine("    {");
            builder.Append("        get => _typeInfo").Append(index).Append(" ??= new GeneratedTypeInfo").Append(index)
                .Append(isObject ? "<object>" : "").AppendLine("(Options, RuntimeConverters);");
            builder.AppendLine("    }");
            builder.AppendLine();

            AppendGeneratedTypeAttributes(builder, "    ");
            builder.Append("    private sealed class GeneratedTypeInfo").Append(index).Append(isObject ? "<T>" : "")
                .Append(" : global::SharpYaml.YamlTypeInfo<").Append(implementationType).AppendLine(">");
            builder.AppendLine("    {");
            builder.AppendLine("        private readonly RuntimeCustomConverterCache _runtimeConverters;");
            builder.AppendLine();
            builder.AppendLine("        public GeneratedTypeInfo" + index + "(global::SharpYaml.YamlSerializerOptions options, RuntimeCustomConverterCache runtimeConverters) : base(options)");
            builder.AppendLine("        {");
            builder.AppendLine("            _runtimeConverters = runtimeConverters;");
            builder.AppendLine("        }");
            builder.AppendLine();
            builder.Append("        public override void Write(global::SharpYaml.Serialization.YamlWriter writer, ").Append(implementationType).AppendLine(" value)");
            builder.AppendLine("        {");
            builder.AppendLine("            if (writer is null)");
            builder.AppendLine("            {");
            builder.AppendLine("                throw new global::System.ArgumentNullException(nameof(writer));");
            builder.AppendLine("            }");
            builder.Append("            WriteValue").Append(index).AppendLine("(writer, value, _runtimeConverters);");
            builder.AppendLine("        }");
            builder.AppendLine();
            builder.Append("        public override ").Append(implementationType).AppendLine(" Read(global::SharpYaml.Serialization.YamlReader reader)");
            builder.AppendLine("        {");
            builder.Append("            return ").Append(isObject ? "(T)" : "").Append("ReadValue").Append(index).AppendLine("(reader, _runtimeConverters);");
            builder.AppendLine("        }");
            builder.AppendLine("    }");
            builder.AppendLine();
        }

        for (var index = 0; index < types.Length; index++)
        {
            var typeName = types[index].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var generationMode = model.SourceGenerationOptions.GenerationMode ?? 0;
            var emitWrite = generationMode == 0 || (generationMode & 1) != 0;
            var emitRead = generationMode == 0 || (generationMode & 2) != 0;
            if (emitWrite)
            {
                EmitWriteValue(builder, index, types[index], typeName, derivedTypeMappings, indexByType, propertyNamingPolicy, model.SourceGenerationOptions);
            }
            else
            {
                EmitUnsupportedWriteValue(builder, index, typeName);
            }

            builder.AppendLine();
            if (emitRead)
            {
                EmitReadValue(builder, index, types[index], typeName, derivedTypeMappings, indexByType, propertyNamingPolicy, model.SourceGenerationOptions);
            }
            else
            {
                EmitUnsupportedReadValue(builder, index, types[index], typeName);
            }

            builder.AppendLine();
        }

        s_memberReaders?.Emit(builder);
        builder.AppendLine("}");
        return builder.ToString();
    }

    private static void EmitSourceGenerationConverterFields(StringBuilder builder, SourceGenerationOptionsModel sourceGenerationOptions)
    {
        if (sourceGenerationOptions.ConverterTypes.IsDefaultOrEmpty)
        {
            return;
        }

        for (var i = 0; i < sourceGenerationOptions.ConverterTypes.Length; i++)
        {
            var converterTypeName = sourceGenerationOptions.ConverterTypes[i].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append("    private static readonly ").Append(converterTypeName).Append(' ').Append(GetSourceGenerationConverterFieldName(i)).Append(" = new ").Append(converterTypeName).AppendLine("();");
        }

        builder.AppendLine();
    }

    private static void AppendGeneratedTypeAttributes(StringBuilder builder, string indent)
    {
        builder.Append(indent)
            .Append("[global::System.CodeDom.Compiler.GeneratedCode(")
            .Append(ToLiteral(GeneratedCodeTool))
            .Append(", ")
            .Append(ToLiteral(GeneratedCodeVersion))
            .AppendLine(")]");
        builder.Append(indent).AppendLine("[global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]");
    }

    private static string GetSourceGenerationConverterFieldName(int converterIndex)
        => "s_sourceGenerationConverter" + converterIndex.ToString(global::System.Globalization.CultureInfo.InvariantCulture);

    private static ImmutableArray<ITypeSymbol> CollectRuntimeCustomConverterTypes(ImmutableArray<ITypeSymbol> types)
    {
        var builder = ImmutableArray.CreateBuilder<ITypeSymbol>();
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);

        foreach (var type in types)
        {
            AddRuntimeCustomConverterType(type, includeMembers: true, builder, seen);
        }

        return builder.ToImmutable();
    }

    private static void AddRuntimeCustomConverterType(
        ITypeSymbol type,
        bool includeMembers,
        ImmutableArray<ITypeSymbol>.Builder builder,
        HashSet<ITypeSymbol> seen)
    {
        if (!seen.Add(type))
        {
            return;
        }

        builder.Add(type);

        if (type is IArrayTypeSymbol arrayType)
        {
            AddRuntimeCustomConverterType(arrayType.ElementType, includeMembers: true, builder, seen);
            return;
        }

        if (type is not INamedTypeSymbol namedType)
        {
            return;
        }

        if (namedType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T && namedType.TypeArguments.Length == 1)
        {
            AddRuntimeCustomConverterType(namedType.TypeArguments[0], includeMembers: includeMembers, builder, seen);
        }

        if (TryGetSequenceElementType(type, out var elementType, out _))
        {
            AddRuntimeCustomConverterType(elementType, includeMembers: true, builder, seen);
            return;
        }

        if (TryGetDictionaryTypes(type, out var keyType, out var valueType, out _))
        {
            AddRuntimeCustomConverterType(keyType, includeMembers: true, builder, seen);
            AddRuntimeCustomConverterType(valueType, includeMembers: true, builder, seen);
            return;
        }

        foreach (var typeArgument in namedType.TypeArguments)
        {
            AddRuntimeCustomConverterType(typeArgument, includeMembers: true, builder, seen);
        }

        if (!includeMembers || IsKnownScalar(type) || IsYamlNodeType(type) || IsUntypedObject(type))
        {
            return;
        }

        foreach (var member in GetSerializableMembers(namedType))
        {
            var memberType = GetMemberType(member);
            if (memberType is not null)
            {
                AddRuntimeCustomConverterType(memberType, includeMembers: true, builder, seen);
            }
        }
    }

    private static void EmitRuntimeCustomConverterHelpers(StringBuilder builder, SourceGenerationOptionsModel sourceGenerationOptions, ImmutableArray<ITypeSymbol> runtimeCustomConverterTypes)
    {
        builder.AppendLine("    private static readonly global::System.Type[] s_runtimeCustomConverterTypes =");
        builder.AppendLine("    [");
        foreach (var type in runtimeCustomConverterTypes)
        {
            builder.Append("        typeof(").Append(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).AppendLine("),");
        }

        builder.AppendLine("    ];");
        builder.AppendLine();
        AppendGeneratedTypeAttributes(builder, "    ");
        builder.AppendLine("    private sealed class RuntimeCustomConverterCache");
        builder.AppendLine("    {");
        builder.AppendLine("        private readonly global::System.Collections.Generic.Dictionary<global::System.Type, global::SharpYaml.Serialization.YamlConverter>? _converters;");
        builder.AppendLine();
        builder.AppendLine("        public RuntimeCustomConverterCache(global::SharpYaml.YamlSerializerOptions options)");
        builder.AppendLine("        {");
        builder.AppendLine("            var converters = options.Converters;");
        builder.AppendLine("            if (converters.Count == 0)");
        builder.AppendLine("            {");
        builder.AppendLine("                return;");
        builder.AppendLine("            }");
        builder.AppendLine();
        builder.AppendLine("            for (var typeIndex = 0; typeIndex < s_runtimeCustomConverterTypes.Length; typeIndex++)");
        builder.AppendLine("            {");
        builder.AppendLine("                var typeToConvert = s_runtimeCustomConverterTypes[typeIndex];");
        builder.AppendLine("                if (TryResolve(options, typeToConvert, out var converter))");
        builder.AppendLine("                {");
        builder.AppendLine("                    _converters ??= new global::System.Collections.Generic.Dictionary<global::System.Type, global::SharpYaml.Serialization.YamlConverter>();");
        builder.AppendLine("                    _converters[typeToConvert] = converter;");
        builder.AppendLine("                }");
        builder.AppendLine("            }");
        builder.AppendLine("        }");
        builder.AppendLine();
        builder.AppendLine("        public bool TryGetConverter(global::System.Type typeToConvert, out global::SharpYaml.Serialization.YamlConverter? converter)");
        builder.AppendLine("        {");
        builder.AppendLine("            if (_converters is not null && _converters.TryGetValue(typeToConvert, out var cached))");
        builder.AppendLine("            {");
        builder.AppendLine("                converter = cached;");
        builder.AppendLine("                return true;");
        builder.AppendLine("            }");
        builder.AppendLine();
        builder.AppendLine("            converter = null;");
        builder.AppendLine("            return false;");
        builder.AppendLine("        }");
        builder.AppendLine();
        builder.AppendLine("        private static bool TryResolve(global::SharpYaml.YamlSerializerOptions options, global::System.Type typeToConvert, out global::SharpYaml.Serialization.YamlConverter? converter)");
        builder.AppendLine("        {");
        builder.AppendLine("            // An exact match (same precedence rule as System.Text.Json: first matching converter wins) always");
        builder.AppendLine("            // takes priority over the Nullable<T>-unwrapping fallback below, regardless of registration order -");
        builder.AppendLine("            // otherwise a converter registered for T ahead of one explicitly registered for T? would incorrectly");
        builder.AppendLine("            // shadow the more specific one for a T? lookup.");
        builder.AppendLine("            if (TryFindConverter(options, typeToConvert, matchNullableUnderlyingType: false, out converter))");
        builder.AppendLine("            {");
        builder.AppendLine("                return true;");
        builder.AppendLine("            }");
        builder.AppendLine();
        builder.AppendLine("            if (global::System.Nullable.GetUnderlyingType(typeToConvert) is not null");
        builder.AppendLine("                && TryFindConverter(options, typeToConvert, matchNullableUnderlyingType: true, out converter))");
        builder.AppendLine("            {");
        builder.AppendLine("                return true;");
        builder.AppendLine("            }");
        builder.AppendLine();
        builder.AppendLine("            converter = null;");
        builder.AppendLine("            return false;");
        builder.AppendLine("        }");
        builder.AppendLine();
        builder.AppendLine("        // matchNullableUnderlyingType: matches a plain (non-factory) converter against typeToConvert's");
        builder.AppendLine("        // Nullable<T> underlying type instead of the type itself.");
        builder.AppendLine("        // Factories are skipped in this pass - they already receive typeToConvert as-is and can unwrap it");
        builder.AppendLine("        // themselves if they choose to support Nullable<T>.");
        builder.AppendLine("        private static bool TryFindConverter(global::SharpYaml.YamlSerializerOptions options, global::System.Type typeToConvert, bool matchNullableUnderlyingType, out global::SharpYaml.Serialization.YamlConverter? converter)");
        builder.AppendLine("        {");
        builder.AppendLine("            var matchedType = matchNullableUnderlyingType ? global::System.Nullable.GetUnderlyingType(typeToConvert)! : typeToConvert;");
        builder.AppendLine("            var converters = options.Converters;");
        builder.AppendLine("            for (var i = 0; i < converters.Count; i++)");
        builder.AppendLine("            {");
        builder.AppendLine("                var candidate = converters[i];");
        if (!sourceGenerationOptions.ConverterTypes.IsDefaultOrEmpty)
        {
            builder.AppendLine("                if (IsSourceGenerationConverter(candidate))");
            builder.AppendLine("                {");
            builder.AppendLine("                    continue;");
            builder.AppendLine("                }");
            builder.AppendLine();
        }

        builder.AppendLine("                if (candidate is global::SharpYaml.Serialization.YamlConverterFactory factory)");
        builder.AppendLine("                {");
        builder.AppendLine("                    if (matchNullableUnderlyingType || !factory.CanConvert(typeToConvert))");
        builder.AppendLine("                    {");
        builder.AppendLine("                        continue;");
        builder.AppendLine("                    }");
        builder.AppendLine();
        builder.AppendLine("                    var created = factory.CreateConverter(typeToConvert, options);");
        builder.AppendLine("                    if (created is null || !created.CanConvert(typeToConvert))");
        builder.AppendLine("                    {");
        builder.AppendLine("                        throw new global::System.InvalidOperationException($\"Converter factory '{factory.GetType()}' returned an invalid converter for '{typeToConvert}'.\");");
        builder.AppendLine("                    }");
        builder.AppendLine();
        builder.AppendLine("                    converter = created;");
        builder.AppendLine("                    return true;");
        builder.AppendLine("                }");
        builder.AppendLine();
        builder.AppendLine("                if (candidate.CanConvert(matchedType))");
        builder.AppendLine("                {");
        builder.AppendLine("                    converter = candidate;");
        builder.AppendLine("                    return true;");
        builder.AppendLine("                }");
        builder.AppendLine("            }");
        builder.AppendLine();
        builder.AppendLine("            converter = null;");
        builder.AppendLine("            return false;");
        builder.AppendLine("        }");
        builder.AppendLine("    }");

        if (sourceGenerationOptions.ConverterTypes.IsDefaultOrEmpty)
        {
            return;
        }

        builder.AppendLine();
        builder.AppendLine("    private static bool IsSourceGenerationConverter(global::SharpYaml.Serialization.YamlConverter converter)");
        builder.AppendLine("        => ");
        for (var i = 0; i < sourceGenerationOptions.ConverterTypes.Length; i++)
        {
            builder.Append("            global::System.Object.ReferenceEquals(converter, ").Append(GetSourceGenerationConverterFieldName(i)).Append(')');
            builder.AppendLine(i == sourceGenerationOptions.ConverterTypes.Length - 1 ? ";" : " ||");
        }
    }

    // A context generated for deserialization only keeps the WriteValue signature, so nested calls still compile, but skips the writer code.
    private static void EmitUnsupportedWriteValue(StringBuilder builder, int index, string typeName)
    {
        builder.Append("    private static void WriteValue").Append(index)
            .Append("(global::SharpYaml.Serialization.YamlWriter writer, ").Append(typeName).AppendLine(" value, RuntimeCustomConverterCache runtimeConverters)");
        builder.AppendLine("    {");
        builder.AppendLine("        throw new global::System.NotSupportedException(\"This source-generated context was generated for deserialization only (YamlSourceGenerationMode.Deserialization), so it cannot serialize.\");");
        builder.AppendLine("    }");
    }

    // The mirror of EmitUnsupportedWriteValue for a context generated for serialization only.
    private static void EmitUnsupportedReadValue(StringBuilder builder, int index, ITypeSymbol typeSymbol, string typeName)
    {
        builder.Append("    private static ").Append(typeName).Append(typeSymbol.IsReferenceType ? "?" : string.Empty).Append(" ReadValue").Append(index)
            .AppendLine("(global::SharpYaml.Serialization.YamlReader reader, RuntimeCustomConverterCache runtimeConverters)");
        builder.AppendLine("    {");
        builder.AppendLine("        throw new global::System.NotSupportedException(\"This source-generated context was generated for serialization only (YamlSourceGenerationMode.Serialization), so it cannot deserialize.\");");
        builder.AppendLine("    }");
    }

    private static void EmitWriteValue(
        StringBuilder builder,
        int index,
        ITypeSymbol typeSymbol,
        string typeName,
        ImmutableArray<DerivedTypeMappingModel> derivedTypeMappings,
        Dictionary<ITypeSymbol, int> indexByType,
        JsonNamingPolicy? propertyNamingPolicy,
        SourceGenerationOptionsModel sourceGenerationOptions)
    {
        var attributeConverterTypeName = GetYamlConverterAttributeTypeName((ISymbol)typeSymbol);

        builder.Append("    private static void WriteValue").Append(index)
            .Append("(global::SharpYaml.Serialization.YamlWriter writer, ").Append(typeName).AppendLine(" value, RuntimeCustomConverterCache runtimeConverters)");
        builder.AppendLine("    {");
        if (attributeConverterTypeName is not null)
        {
            if (typeSymbol.IsReferenceType)
            {
                builder.AppendLine("        if (value is null)");
                builder.AppendLine("        {");
                builder.AppendLine("            writer.WriteNullValue();");
                builder.AppendLine("            return;");
                builder.AppendLine("        }");
            }

            builder.Append("        global::SharpYaml.Serialization.YamlConverter attributeConverter = new ").Append(attributeConverterTypeName).AppendLine("();");
            builder.AppendLine("        if (attributeConverter is global::SharpYaml.Serialization.YamlConverterFactory factory)");
            builder.AppendLine("        {");
            builder.AppendLine("            var converterOptions = writer.Options;");
            builder.Append("            var created = factory.CreateConverter(typeof(").Append(typeName).AppendLine("), converterOptions);");
            builder.AppendLine("            if (created is null || !created.CanConvert(typeof(" + typeName + ")))");
            builder.AppendLine("            {");
            builder.AppendLine("                throw new global::System.InvalidOperationException(\"Converter factory returned an invalid converter.\");");
            builder.AppendLine("            }");
            builder.AppendLine("            created.Write(writer, value);");
            builder.AppendLine("            return;");
            builder.AppendLine("        }");
            builder.AppendLine("        attributeConverter.Write(writer, value);");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        EmitWriteWithRuntimeCustomConverter(builder, typeSymbol, typeName, "value", indent: "        ", emitReturn: true, variableSuffix: "Root" + index.ToString(global::System.Globalization.CultureInfo.InvariantCulture));

        if (TryEmitWriteWithStaticOptionsConverter(builder, sourceGenerationOptions, typeSymbol, "value", indent: "        ", emitReturn: true))
        {
            builder.AppendLine("    }");
            return;
        }

        if (IsBigInteger(typeSymbol))
        {
            TryEmitWriteScalar(builder, typeSymbol, "value", "        ");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol is INamedTypeSymbol nullableType && nullableType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            var underlyingType = nullableType.TypeArguments[0];
            builder.AppendLine("        if (!value.HasValue)");
            builder.AppendLine("        {");
            builder.AppendLine("            writer.WriteNullValue();");
            builder.AppendLine("            return;");
            builder.AppendLine("        }");
            builder.AppendLine();
            builder.AppendLine("        var underlying = value.Value;");

            if (!TryEmitWriteScalar(builder, underlyingType, "underlying", indent: "        "))
            {
                builder.AppendLine("        throw new global::System.NotSupportedException(\"The generated YAML serializer does not support this nullable scalar type.\");");
            }

            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_String)
        {
            builder.AppendLine("        writer.WriteString(value);");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Boolean)
        {
            builder.AppendLine("        writer.WriteScalar(value);");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType is SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_Decimal)
        {
            builder.AppendLine("        writer.WriteScalar(value);");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_IntPtr)
        {
            builder.AppendLine("        writer.WriteScalar(value);");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UIntPtr)
        {
            builder.AppendLine("        writer.WriteScalar(value);");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Double)
        {
            builder.AppendLine("        writer.WriteScalar(value);");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Single)
        {
            builder.AppendLine("        writer.WriteScalar(value);");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Char)
        {
            builder.AppendLine("        writer.WriteScalar(value);");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol is INamedTypeSymbol enumType && enumType.TypeKind == TypeKind.Enum)
        {
            builder.AppendLine("        writer.WriteScalar(value.ToString());");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (IsYamlNodeType(typeSymbol))
        {
            EmitWriteWithYamlNodeConverter(builder, typeName, "value", indent: "        ");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (IsUntypedObject(typeSymbol))
        {
            EmitWriteWithUntypedObjectConverter(builder, "value", indent: "        ");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (TryGetArrayElementType(typeSymbol, out var arrayElementType))
        {
            builder.AppendLine("        if (value is null)");
            builder.AppendLine("        {");
            builder.AppendLine("            writer.WriteNullValue();");
            builder.AppendLine("            return;");
            builder.AppendLine("        }");
            builder.AppendLine();
            builder.AppendLine("        if (writer.TryWriteReference(value)) { return; }");
            builder.AppendLine();
            builder.AppendLine("        writer.WriteStartSequence();");
            builder.AppendLine("        for (var i = 0; i < value.Length; i++)");
            builder.AppendLine("        {");
            builder.AppendLine("            var element = value[i];");
            EmitWriteKnownType(builder, sourceGenerationOptions, arrayElementType, indexByType, "element", indent: "            ");
            builder.AppendLine("        }");
            builder.AppendLine("        writer.WriteEndSequence();");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (TryGetSequenceElementType(typeSymbol, out var sequenceElementType, out var sequenceKind))
        {
            if (sequenceKind == SequenceKind.ImmutableArray)
            {
                builder.AppendLine("        if (value.IsDefault)");
                builder.AppendLine("        {");
                builder.AppendLine("            writer.WriteNullValue();");
                builder.AppendLine("            return;");
                builder.AppendLine("        }");
                builder.AppendLine();
                builder.AppendLine("        writer.WriteStartSequence();");
                builder.AppendLine("        for (var i = 0; i < value.Length; i++)");
                builder.AppendLine("        {");
                builder.AppendLine("            var element = value[i];");
                EmitWriteKnownType(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", indent: "            ");
                builder.AppendLine("        }");
                builder.AppendLine("        writer.WriteEndSequence();");
                builder.AppendLine("        return;");
                builder.AppendLine("    }");
                return;
            }

            builder.AppendLine("        if (value is null)");
            builder.AppendLine("        {");
            builder.AppendLine("            writer.WriteNullValue();");
            builder.AppendLine("            return;");
            builder.AppendLine("        }");
            builder.AppendLine();
            builder.AppendLine("        if (writer.TryWriteReference(value)) { return; }");
            builder.AppendLine();
            builder.AppendLine("        writer.WriteStartSequence();");
            if (sequenceKind == SequenceKind.List)
            {
                builder.AppendLine("        for (var i = 0; i < value.Count; i++)");
                builder.AppendLine("        {");
                builder.AppendLine("            var element = value[i];");
                EmitWriteKnownType(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", indent: "            ");
                builder.AppendLine("        }");
            }
            else
            {
                builder.AppendLine("        foreach (var element in value)");
                builder.AppendLine("        {");
                EmitWriteKnownType(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", indent: "            ");
                builder.AppendLine("        }");
            }
            builder.AppendLine("        writer.WriteEndSequence();");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (TryGetDictionaryTypes(typeSymbol, out var dictionaryKeyType, out var dictionaryValueType, out _))
        {
            builder.AppendLine("        if (value is null)");
            builder.AppendLine("        {");
            builder.AppendLine("            writer.WriteNullValue();");
            builder.AppendLine("            return;");
            builder.AppendLine("        }");
            builder.AppendLine();
            builder.AppendLine("        if (writer.TryWriteReference(value)) { return; }");
            builder.AppendLine();
            builder.AppendLine("        writer.WriteStartMapping();");
            builder.AppendLine("        foreach (var pair in value)");
            builder.AppendLine("        {");

            if (dictionaryKeyType.SpecialType == SpecialType.System_String)
            {
                builder.AppendLine("            var key = writer.ConvertDictionaryKey(pair.Key);");
                builder.AppendLine("            writer.WritePropertyName(key);");
            }
            else if (dictionaryKeyType is INamedTypeSymbol enumKeyType && enumKeyType.TypeKind == TypeKind.Enum)
            {
                builder.AppendLine("            writer.WritePropertyName(pair.Key.ToString());");
            }
            else if (dictionaryKeyType.SpecialType == SpecialType.System_Boolean)
            {
                builder.AppendLine("            writer.WritePropertyName(pair.Key ? \"true\" : \"false\");");
            }
            else if (dictionaryKeyType.SpecialType == SpecialType.System_Double)
            {
                builder.AppendLine("            var keyText = double.IsPositiveInfinity(pair.Key) ? \".inf\" : double.IsNegativeInfinity(pair.Key) ? \"-.inf\" : double.IsNaN(pair.Key) ? \".nan\" : pair.Key.ToString(\"R\", global::System.Globalization.CultureInfo.InvariantCulture);");
                builder.AppendLine("            writer.WritePropertyName(keyText);");
            }
            else if (dictionaryKeyType.SpecialType == SpecialType.System_Single)
            {
                builder.AppendLine("            var keyText = float.IsPositiveInfinity(pair.Key) ? \".inf\" : float.IsNegativeInfinity(pair.Key) ? \"-.inf\" : float.IsNaN(pair.Key) ? \".nan\" : pair.Key.ToString(\"R\", global::System.Globalization.CultureInfo.InvariantCulture);");
                builder.AppendLine("            writer.WritePropertyName(keyText);");
            }
            else if (dictionaryKeyType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.DateTime")
            {
                builder.AppendLine("            writer.WritePropertyName(pair.Key.ToString(\"O\", global::System.Globalization.CultureInfo.InvariantCulture));");
            }
            else if (dictionaryKeyType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.DateTimeOffset")
            {
                builder.AppendLine("            writer.WritePropertyName(pair.Key.ToString(\"O\", global::System.Globalization.CultureInfo.InvariantCulture));");
            }
            else if (dictionaryKeyType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.Guid")
            {
                builder.AppendLine("            writer.WritePropertyName(pair.Key.ToString(\"D\"));");
            }
            else if (dictionaryKeyType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.TimeSpan")
            {
                builder.AppendLine("            writer.WritePropertyName(pair.Key.ToString(\"c\", global::System.Globalization.CultureInfo.InvariantCulture));");
            }
            else if (!IsKnownScalar(dictionaryKeyType))
            {
                builder.AppendLine("            writer.WriteStartMappingKey();");
                EmitWriteKnownType(builder, sourceGenerationOptions, dictionaryKeyType, indexByType, "pair.Key", indent: "            ");
                builder.AppendLine("            writer.WriteEndMappingKey();");
            }
            else
            {
                builder.AppendLine("            writer.WritePropertyName(((global::System.IFormattable)pair.Key).ToString(null, global::System.Globalization.CultureInfo.InvariantCulture));");
            }

            EmitWriteKnownType(builder, sourceGenerationOptions, dictionaryValueType, indexByType, "pair.Value", indent: "            ");
            builder.AppendLine("        }");
            builder.AppendLine("        writer.WriteEndMapping();");
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol is INamedTypeSymbol interfaceType && interfaceType.TypeKind == TypeKind.Interface)
        {
            builder.AppendLine("        if (value is null)");
            builder.AppendLine("        {");
            builder.AppendLine("            writer.WriteNullValue();");
            builder.AppendLine("            return;");
            builder.AppendLine("        }");
            builder.AppendLine();
            builder.AppendLine("        if (writer.TryWriteReference(value)) { return; }");

            if (TryGetPolymorphismInfo(interfaceType, derivedTypeMappings, out var interfacePolymorphism) && interfacePolymorphism.DerivedTypes.Length != 0)
            {
                EmitWriteLifecycleCallbackHelpers(builder, typeName);
                EmitWritePolymorphicDispatch(
                    builder,
                    typeName,
                    interfacePolymorphism,
                    indexByType,
                    sourceGenerationOptions,
                    emitLifecycleCallbacks: true,
                    canWriteBaseObject: false);
                builder.AppendLine("    }");
                return;
            }

            builder.AppendLine("        throw new global::System.NotSupportedException(\"The generated YAML serializer does not support this interface type without polymorphic derived types.\");");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol is INamedTypeSymbol named && (named.TypeKind == TypeKind.Class || named.TypeKind == TypeKind.Struct))
        {
            var emitLifecycleCallbacks =
                (named.TypeKind == TypeKind.Class && (!named.IsSealed || ImplementsAnyYamlLifecycleCallback(named))) ||
                (named.TypeKind == TypeKind.Struct && ImplementsAnyYamlLifecycleCallback(named));

            if (named.TypeKind == TypeKind.Class)
            {
                builder.AppendLine("        if (value is null)");
                builder.AppendLine("        {");
                builder.AppendLine("            writer.WriteNullValue();");
                builder.AppendLine("            return;");
                builder.AppendLine("        }");
            }

            if (named.TypeKind == TypeKind.Class)
            {
                builder.AppendLine();
                builder.AppendLine("        if (writer.TryWriteReference(value)) { return; }");
            }

            if (emitLifecycleCallbacks)
            {
                builder.AppendLine();
                builder.AppendLine("        void InvokeOnSerializing()");
                builder.AppendLine("        {");
                builder.AppendLine("            if (value is global::SharpYaml.Serialization.IYamlOnSerializing onSerializing)");
                builder.AppendLine("            {");
                builder.AppendLine("                try");
                builder.AppendLine("                {");
                builder.AppendLine("                    onSerializing.OnSerializing();");
                builder.AppendLine("                }");
                builder.AppendLine("                catch (global::System.Exception exception)");
                builder.AppendLine("                {");
                builder.Append("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowCallbackInvocationFailed(typeof(").Append(typeName).AppendLine("), \"IYamlOnSerializing.OnSerializing\", exception);");
                builder.AppendLine("                }");
                builder.AppendLine("            }");
                builder.AppendLine("        }");
                builder.AppendLine();
                builder.AppendLine("        void InvokeOnSerialized()");
                builder.AppendLine("        {");
                builder.AppendLine("            if (value is global::SharpYaml.Serialization.IYamlOnSerialized onSerialized)");
                builder.AppendLine("            {");
                builder.AppendLine("                try");
                builder.AppendLine("                {");
                builder.AppendLine("                    onSerialized.OnSerialized();");
                builder.AppendLine("                }");
                builder.AppendLine("                catch (global::System.Exception exception)");
                builder.AppendLine("                {");
                builder.Append("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowCallbackInvocationFailed(typeof(").Append(typeName).AppendLine("), \"IYamlOnSerialized.OnSerialized\", exception);");
                builder.AppendLine("                }");
                builder.AppendLine("            }");
                builder.AppendLine("        }");
                builder.AppendLine();
                builder.AppendLine("        InvokeOnSerializing();");
            }

            if (named.TypeKind == TypeKind.Class && TryGetPolymorphismInfo(named, derivedTypeMappings, out var polymorphism) && polymorphism.DerivedTypes.Length != 0)
            {
                builder.AppendLine();

                var discriminatorPropertyNameExpression = GetDiscriminatorPropertyNameExpression(polymorphism, sourceGenerationOptions);
                var discriminatorStyleOverride = polymorphism.DiscriminatorStyleOverrideValue ?? GetDiscriminatorStyle(sourceGenerationOptions);
                var hasDiscriminatorStyleOverride = discriminatorStyleOverride.HasValue;
                var writeTagForOverride = discriminatorStyleOverride is int writeStyle && DiscriminatorStyleWritesTag(writeStyle);
                var writePropertyForOverride = discriminatorStyleOverride is int writePropertyStyle && DiscriminatorStyleWritesProperty(writePropertyStyle);
                var mayWriteDiscriminatorProperty = !hasDiscriminatorStyleOverride || writePropertyForOverride;

                if (!hasDiscriminatorStyleOverride ||
                    (mayWriteDiscriminatorProperty && discriminatorPropertyNameExpression.Contains("options.", StringComparison.Ordinal)))
                {
                    builder.AppendLine("        var options = writer.Options;");
                }

                if (mayWriteDiscriminatorProperty)
                {
                    builder.Append("        var discriminatorPropertyName = ").Append(discriminatorPropertyNameExpression).AppendLine(";");
                }

                if (!hasDiscriminatorStyleOverride)
                {
                    builder.AppendLine("        var discriminatorStyle = options.PolymorphismOptions.DiscriminatorStyle;");
                }

                for (var i = 0; i < polymorphism.DerivedTypes.Length; i++)
                {
                    var derived = polymorphism.DerivedTypes[i];
                    var derivedTypeName = derived.DerivedType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    if (!indexByType.TryGetValue(derived.DerivedType, out var derivedIndex))
                    {
                        continue;
                    }

                    var derivedLocal = $"derived{derivedIndex}";
                    builder.Append("        if (value is ").Append(derivedTypeName).Append(' ').Append(derivedLocal).AppendLine(")");
                    builder.AppendLine("        {");

                    if (derived.Tag is not null)
                    {
                        if (hasDiscriminatorStyleOverride)
                        {
                            if (writeTagForOverride)
                            {
                                builder.Append("            writer.WriteTag(").Append(ToLiteral(derived.Tag)).AppendLine(");");
                            }
                        }
                        else
                        {
                            builder.Append("            if (discriminatorStyle is global::SharpYaml.YamlTypeDiscriminatorStyle.Tag or global::SharpYaml.YamlTypeDiscriminatorStyle.Both) { writer.WriteTag(")
                                .Append(ToLiteral(derived.Tag)).AppendLine("); }");
                        }
                    }

                    builder.AppendLine("            writer.WriteStartMapping();");
                    if (derived.Discriminator is not null)
                    {
                        if (hasDiscriminatorStyleOverride)
                        {
                            if (writePropertyForOverride)
                            {
                                builder.AppendLine("            writer.WritePropertyName(discriminatorPropertyName);");
                                builder.Append("            writer.WriteScalar(").Append(ToLiteral(derived.Discriminator)).AppendLine(");");
                            }
                        }
                        else
                        {
                            builder.AppendLine("            if (discriminatorStyle is global::SharpYaml.YamlTypeDiscriminatorStyle.Property or global::SharpYaml.YamlTypeDiscriminatorStyle.Both)");
                            builder.AppendLine("            {");
                            builder.AppendLine("                writer.WritePropertyName(discriminatorPropertyName);");
                            builder.Append("                writer.WriteScalar(").Append(ToLiteral(derived.Discriminator)).AppendLine(");");
                            builder.AppendLine("            }");
                        }
                    }
                    builder.Append("            WriteMembers").Append(derivedIndex).Append("(writer, ").Append(derivedLocal).Append(", ")
                        .Append(mayWriteDiscriminatorProperty ? "discriminatorPropertyName" : "null").AppendLine(", runtimeConverters);");
                    builder.AppendLine("            writer.WriteEndMapping();");
                    if (emitLifecycleCallbacks)
                    {
                        builder.AppendLine("            InvokeOnSerialized();");
                    }
                    builder.AppendLine("            return;");
                    builder.AppendLine("        }");
                }

                builder.Append("        if (value.GetType() != typeof(").Append(typeName).AppendLine("))");
                builder.AppendLine("        {");
                builder.Append("            throw new global::System.NotSupportedException($\"Type '{value.GetType()}' is not a registered derived type of '{typeof(")
                    .Append(typeName).AppendLine(")}'.\");");
                builder.AppendLine("        }");
                builder.AppendLine();
            }

            builder.AppendLine("        writer.WriteStartMapping();");

            var extensionData = TryCreateExtensionDataMemberModel(named);
            var members = GetSerializableMembers(named)
                .Where(m => extensionData is null || !SymbolEqualityComparer.Default.Equals(m, extensionData.Symbol))
                .Select(m => CreateMemberModel(m, propertyNamingPolicy))
                .ToImmutableArray();
            builder.Append("        WriteMembers").Append(index).AppendLine("(writer, value, null, runtimeConverters);");
            builder.AppendLine("        writer.WriteEndMapping();");
            if (emitLifecycleCallbacks)
            {
                builder.AppendLine("        InvokeOnSerialized();");
            }
            builder.AppendLine("        return;");
            builder.AppendLine("    }");
            builder.AppendLine();
            EmitWriteMembersMethod(builder, index, typeName, members, extensionData, indexByType, sourceGenerationOptions);
            return;
        }

        builder.AppendLine("        throw new global::System.NotSupportedException(\"The generated YAML serializer does not support this type.\");");
        builder.AppendLine("    }");
    }

    private static void EmitWriteLifecycleCallbackHelpers(StringBuilder builder, string typeName)
    {
        builder.AppendLine();
        builder.AppendLine("        void InvokeOnSerializing()");
        builder.AppendLine("        {");
        builder.AppendLine("            if (value is global::SharpYaml.Serialization.IYamlOnSerializing onSerializing)");
        builder.AppendLine("            {");
        builder.AppendLine("                try");
        builder.AppendLine("                {");
        builder.AppendLine("                    onSerializing.OnSerializing();");
        builder.AppendLine("                }");
        builder.AppendLine("                catch (global::System.Exception exception)");
        builder.AppendLine("                {");
        builder.Append("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowCallbackInvocationFailed(typeof(").Append(typeName).AppendLine("), \"IYamlOnSerializing.OnSerializing\", exception);");
        builder.AppendLine("                }");
        builder.AppendLine("            }");
        builder.AppendLine("        }");
        builder.AppendLine();
        builder.AppendLine("        void InvokeOnSerialized()");
        builder.AppendLine("        {");
        builder.AppendLine("            if (value is global::SharpYaml.Serialization.IYamlOnSerialized onSerialized)");
        builder.AppendLine("            {");
        builder.AppendLine("                try");
        builder.AppendLine("                {");
        builder.AppendLine("                    onSerialized.OnSerialized();");
        builder.AppendLine("                }");
        builder.AppendLine("                catch (global::System.Exception exception)");
        builder.AppendLine("                {");
        builder.Append("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowCallbackInvocationFailed(typeof(").Append(typeName).AppendLine("), \"IYamlOnSerialized.OnSerialized\", exception);");
        builder.AppendLine("                }");
        builder.AppendLine("            }");
        builder.AppendLine("        }");
        builder.AppendLine();
        builder.AppendLine("        InvokeOnSerializing();");
    }

    private static void EmitWritePolymorphicDispatch(
        StringBuilder builder,
        string typeName,
        PolymorphismInfoModel polymorphism,
        Dictionary<ITypeSymbol, int> indexByType,
        SourceGenerationOptionsModel sourceGenerationOptions,
        bool emitLifecycleCallbacks,
        bool canWriteBaseObject)
    {
        builder.AppendLine();

        var discriminatorPropertyNameExpression = GetDiscriminatorPropertyNameExpression(polymorphism, sourceGenerationOptions);
        var discriminatorStyleOverride = polymorphism.DiscriminatorStyleOverrideValue ?? GetDiscriminatorStyle(sourceGenerationOptions);
        var hasDiscriminatorStyleOverride = discriminatorStyleOverride.HasValue;
        var writeTagForOverride = discriminatorStyleOverride is int writeStyle && DiscriminatorStyleWritesTag(writeStyle);
        var writePropertyForOverride = discriminatorStyleOverride is int writePropertyStyle && DiscriminatorStyleWritesProperty(writePropertyStyle);
        var mayWriteDiscriminatorProperty = !hasDiscriminatorStyleOverride || writePropertyForOverride;

        if (!hasDiscriminatorStyleOverride ||
            (mayWriteDiscriminatorProperty && discriminatorPropertyNameExpression.Contains("options.", StringComparison.Ordinal)))
        {
            builder.AppendLine("        var options = writer.Options;");
        }

        if (mayWriteDiscriminatorProperty)
        {
            builder.Append("        var discriminatorPropertyName = ").Append(discriminatorPropertyNameExpression).AppendLine(";");
        }

        if (!hasDiscriminatorStyleOverride)
        {
            builder.AppendLine("        var discriminatorStyle = options.PolymorphismOptions.DiscriminatorStyle;");
        }

        for (var i = 0; i < polymorphism.DerivedTypes.Length; i++)
        {
            var derived = polymorphism.DerivedTypes[i];
            var derivedTypeName = derived.DerivedType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            if (!indexByType.TryGetValue(derived.DerivedType, out var derivedIndex))
            {
                continue;
            }

            var derivedLocal = $"derived{derivedIndex}";
            builder.Append("        if (value is ").Append(derivedTypeName).Append(' ').Append(derivedLocal).AppendLine(")");
            builder.AppendLine("        {");

            if (derived.Tag is not null)
            {
                if (hasDiscriminatorStyleOverride)
                {
                    if (writeTagForOverride)
                    {
                        builder.Append("            writer.WriteTag(").Append(ToLiteral(derived.Tag)).AppendLine(");");
                    }
                }
                else
                {
                    builder.Append("            if (discriminatorStyle is global::SharpYaml.YamlTypeDiscriminatorStyle.Tag or global::SharpYaml.YamlTypeDiscriminatorStyle.Both) { writer.WriteTag(")
                        .Append(ToLiteral(derived.Tag)).AppendLine("); }");
                }
            }

            builder.AppendLine("            writer.WriteStartMapping();");
            if (derived.Discriminator is not null)
            {
                if (hasDiscriminatorStyleOverride)
                {
                    if (writePropertyForOverride)
                    {
                        builder.AppendLine("            writer.WritePropertyName(discriminatorPropertyName);");
                        builder.Append("            writer.WriteScalar(").Append(ToLiteral(derived.Discriminator)).AppendLine(");");
                    }
                }
                else
                {
                    builder.AppendLine("            if (discriminatorStyle is global::SharpYaml.YamlTypeDiscriminatorStyle.Property or global::SharpYaml.YamlTypeDiscriminatorStyle.Both)");
                    builder.AppendLine("            {");
                    builder.AppendLine("                writer.WritePropertyName(discriminatorPropertyName);");
                    builder.Append("                writer.WriteScalar(").Append(ToLiteral(derived.Discriminator)).AppendLine(");");
                    builder.AppendLine("            }");
                }
            }

            builder.Append("            WriteMembers").Append(derivedIndex).Append("(writer, ").Append(derivedLocal).Append(", ")
                .Append(mayWriteDiscriminatorProperty ? "discriminatorPropertyName" : "null").AppendLine(", runtimeConverters);");
            builder.AppendLine("            writer.WriteEndMapping();");
            if (emitLifecycleCallbacks)
            {
                builder.AppendLine("            InvokeOnSerialized();");
            }

            builder.AppendLine("            return;");
            builder.AppendLine("        }");
        }

        if (canWriteBaseObject)
        {
            builder.Append("        if (value.GetType() != typeof(").Append(typeName).AppendLine("))");
            builder.AppendLine("        {");
            builder.Append("            throw new global::System.NotSupportedException($\"Type '{value.GetType()}' is not a registered derived type of '{typeof(")
                .Append(typeName).AppendLine(")}'.\");");
            builder.AppendLine("        }");
            builder.AppendLine();
        }
        else
        {
            builder.Append("        throw new global::System.NotSupportedException($\"Type '{value.GetType()}' is not a registered derived type of '{typeof(")
                .Append(typeName).AppendLine(")}'.\");");
        }
    }

    private static void EmitWriteMembersMethod(StringBuilder builder, int index, string typeName, ImmutableArray<MemberModel> members, ExtensionDataMemberModel? extensionData, Dictionary<ITypeSymbol, int> indexByType, SourceGenerationOptionsModel sourceGenerationOptions)
    {
        builder.Append("    private static void WriteMembers").Append(index)
            .Append("(global::SharpYaml.Serialization.YamlWriter writer, ").Append(typeName)
            .AppendLine(" value, string? discriminatorPropertyName, RuntimeCustomConverterCache runtimeConverters)");
        builder.AppendLine("    {");
        var defaultIgnoreCondition = GetDefaultIgnoreCondition(sourceGenerationOptions);
        var sortedMappingOrder = GetSortedMappingOrder(sourceGenerationOptions);
        if ((defaultIgnoreCondition is null && members.Any(static member => member.IgnoreCondition is null)) ||
            (sortedMappingOrder is null && extensionData is not null))
        {
            builder.AppendLine("        var options = writer.Options;");
            builder.AppendLine();
        }

        foreach (var member in members)
        {
            var memberValueVar = "__value" + index + "_" + member.Symbol.Name;
            var nameVar = "__name" + index + "_" + member.Symbol.Name;

            EmitWriteMember(builder, member, indexByType, memberValueVar, nameVar, defaultIgnoreCondition, sourceGenerationOptions);
        }

        if (extensionData is not null)
        {
            builder.AppendLine();
            builder.Append("        var extensionData = value.").Append(extensionData.Symbol.Name).AppendLine(";");
            builder.AppendLine("        if (extensionData is not null)");
            builder.AppendLine("        {");

            if (extensionData.Kind == ExtensionDataKind.Dictionary)
            {
                var valueTypeName = (extensionData.DictionaryValueType ?? throw new InvalidOperationException("Extension data dictionary value type is missing."))
                    .ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

                EmitWriteExtensionDataDictionaryEntries(builder, valueTypeName, sortedMappingOrder);
            }
            else
            {
                EmitWriteExtensionDataMappingEntries(builder, sortedMappingOrder);
            }

            builder.AppendLine("        }");
        }

        builder.AppendLine("    }");
    }

    private static void EmitWriteExtensionDataDictionaryEntries(StringBuilder builder, string valueTypeName, bool? sortedMappingOrder)
    {
        EmitMappingOrderBranch(
            builder,
            sortedMappingOrder,
            "            ",
            sortedIndent =>
            {
                builder.Append(sortedIndent).Append("var items = new global::System.Collections.Generic.List<global::System.Collections.Generic.KeyValuePair<string, ").Append(valueTypeName).AppendLine(">>(extensionData.Count);");
                builder.Append(sortedIndent).AppendLine("foreach (var pair in extensionData)");
                builder.Append(sortedIndent).AppendLine("{");
                builder.Append(sortedIndent).AppendLine("    items.Add(pair);");
                builder.Append(sortedIndent).AppendLine("}");
                builder.Append(sortedIndent).AppendLine("items.Sort(static (x, y) => global::System.String.CompareOrdinal(x.Key, y.Key));");
                builder.Append(sortedIndent).AppendLine("for (var i = 0; i < items.Count; i++)");
                builder.Append(sortedIndent).AppendLine("{");
                builder.Append(sortedIndent).AppendLine("    var key = items[i].Key;");
                EmitWriteExtensionDataEntryKeyGuard(builder, sortedIndent + "    ");
                builder.Append(sortedIndent).AppendLine("    writer.WritePropertyName(key);");
                builder.Append(sortedIndent).AppendLine("    var extensionValue = items[i].Value;");
                EmitWriteExtensionDataValue(builder, valueTypeName, sortedIndent + "    ");
                builder.Append(sortedIndent).AppendLine("}");
            },
            declarationIndent =>
            {
                builder.Append(declarationIndent).AppendLine("foreach (var pair in extensionData)");
                builder.Append(declarationIndent).AppendLine("{");
                builder.Append(declarationIndent).AppendLine("    var key = pair.Key;");
                EmitWriteExtensionDataEntryKeyGuard(builder, declarationIndent + "    ");
                builder.Append(declarationIndent).AppendLine("    writer.WritePropertyName(key);");
                builder.Append(declarationIndent).AppendLine("    var extensionValue = pair.Value;");
                EmitWriteExtensionDataValue(builder, valueTypeName, declarationIndent + "    ");
                builder.Append(declarationIndent).AppendLine("}");
            });
    }

    private static void EmitWriteExtensionDataMappingEntries(StringBuilder builder, bool? sortedMappingOrder)
    {
        builder.AppendLine("            var list = (global::System.Collections.Generic.IList<global::System.Collections.Generic.KeyValuePair<global::SharpYaml.Model.YamlElement, global::SharpYaml.Model.YamlElement?>>)extensionData;");
        EmitMappingOrderBranch(
            builder,
            sortedMappingOrder,
            "            ",
            sortedIndent =>
            {
                builder.Append(sortedIndent).AppendLine("var items = new global::System.Collections.Generic.List<global::System.Collections.Generic.KeyValuePair<string, global::SharpYaml.Model.YamlElement?>>(list.Count);");
                builder.Append(sortedIndent).AppendLine("for (var i = 0; i < list.Count; i++)");
                builder.Append(sortedIndent).AppendLine("{");
                builder.Append(sortedIndent).AppendLine("    var pair = list[i];");
                builder.Append(sortedIndent).AppendLine("    if (pair.Key is not global::SharpYaml.Model.YamlValue keyValue)");
                builder.Append(sortedIndent).AppendLine("    {");
                builder.Append(sortedIndent).AppendLine("        throw new global::SharpYaml.YamlException(global::SharpYaml.Mark.Empty, global::SharpYaml.Mark.Empty, \"Only scalar mapping keys are supported for extension data.\");");
                builder.Append(sortedIndent).AppendLine("    }");
                builder.Append(sortedIndent).AppendLine("    items.Add(new global::System.Collections.Generic.KeyValuePair<string, global::SharpYaml.Model.YamlElement?>(keyValue.Value, pair.Value));");
                builder.Append(sortedIndent).AppendLine("}");
                builder.Append(sortedIndent).AppendLine("items.Sort(static (x, y) => global::System.String.CompareOrdinal(x.Key, y.Key));");
                builder.Append(sortedIndent).AppendLine("for (var i = 0; i < items.Count; i++)");
                builder.Append(sortedIndent).AppendLine("{");
                builder.Append(sortedIndent).AppendLine("    var key = items[i].Key;");
                EmitWriteExtensionDataEntryKeyGuard(builder, sortedIndent + "    ");
                builder.Append(sortedIndent).AppendLine("    writer.WritePropertyName(key);");
                builder.Append(sortedIndent).AppendLine("    var extensionValue = items[i].Value;");
                EmitWriteExtensionDataYamlNodeValue(builder, sortedIndent + "    ");
                builder.Append(sortedIndent).AppendLine("}");
            },
            declarationIndent =>
            {
                builder.Append(declarationIndent).AppendLine("for (var i = 0; i < list.Count; i++)");
                builder.Append(declarationIndent).AppendLine("{");
                builder.Append(declarationIndent).AppendLine("    var pair = list[i];");
                builder.Append(declarationIndent).AppendLine("    if (pair.Key is not global::SharpYaml.Model.YamlValue keyValue)");
                builder.Append(declarationIndent).AppendLine("    {");
                builder.Append(declarationIndent).AppendLine("        throw new global::SharpYaml.YamlException(global::SharpYaml.Mark.Empty, global::SharpYaml.Mark.Empty, \"Only scalar mapping keys are supported for extension data.\");");
                builder.Append(declarationIndent).AppendLine("    }");
                builder.Append(declarationIndent).AppendLine("    var key = keyValue.Value;");
                EmitWriteExtensionDataEntryKeyGuard(builder, declarationIndent + "    ");
                builder.Append(declarationIndent).AppendLine("    writer.WritePropertyName(key);");
                builder.Append(declarationIndent).AppendLine("    var extensionValue = pair.Value;");
                EmitWriteExtensionDataYamlNodeValue(builder, declarationIndent + "    ");
                builder.Append(declarationIndent).AppendLine("}");
            });
    }

    private static void EmitMappingOrderBranch(StringBuilder builder, bool? sortedMappingOrder, string indent, Action<string> emitSorted, Action<string> emitDeclaration)
    {
        if (sortedMappingOrder.HasValue)
        {
            if (sortedMappingOrder.Value)
            {
                emitSorted(indent);
            }
            else
            {
                emitDeclaration(indent);
            }

            return;
        }

        builder.Append(indent).AppendLine("if (options.MappingOrder == global::SharpYaml.YamlMappingOrderPolicy.Sorted)");
        builder.Append(indent).AppendLine("{");
        emitSorted(indent + "    ");
        builder.Append(indent).AppendLine("}");
        builder.Append(indent).AppendLine("else");
        builder.Append(indent).AppendLine("{");
        emitDeclaration(indent + "    ");
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitWriteExtensionDataEntryKeyGuard(StringBuilder builder, string indent)
    {
        builder.Append(indent).AppendLine("if (discriminatorPropertyName is not null && global::System.String.Equals(key, discriminatorPropertyName, global::System.StringComparison.Ordinal))");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).AppendLine("    continue;");
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitWriteExtensionDataValue(StringBuilder builder, string valueTypeName, string indent)
    {
        builder.Append(indent).AppendLine("if (extensionValue is null)");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).AppendLine("    writer.WriteNullValue();");
        builder.Append(indent).AppendLine("}");
        builder.Append(indent).AppendLine("else");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).Append("    var converter = writer.GetConverter(typeof(").Append(valueTypeName).AppendLine("));");
        builder.Append(indent).AppendLine("    converter.Write(writer, extensionValue);");
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitWriteExtensionDataYamlNodeValue(StringBuilder builder, string indent)
    {
        builder.Append(indent).AppendLine("if (extensionValue is null)");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).AppendLine("    writer.WriteNullValue();");
        builder.Append(indent).AppendLine("}");
        builder.Append(indent).AppendLine("else");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).AppendLine("    var converter = writer.GetConverter(typeof(global::SharpYaml.Model.YamlNode));");
        builder.Append(indent).AppendLine("    converter.Write(writer, extensionValue);");
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitWriteMember(
        StringBuilder builder,
        MemberModel member,
        Dictionary<ITypeSymbol, int> indexByType,
        string memberValueVar,
        string nameVar,
        int? defaultIgnoreCondition,
        SourceGenerationOptionsModel sourceGenerationOptions)
    {
        var ignoreCondition = member.IgnoreCondition ?? defaultIgnoreCondition;
        if (ignoreCondition.HasValue)
        {
            EmitWriteMemberWithKnownIgnoreCondition(builder, member, indexByType, memberValueVar, nameVar, ignoreCondition.Value, sourceGenerationOptions);
            return;
        }

        builder.Append("        var ").Append(memberValueVar).Append(" = ").Append(member.AccessExpression).AppendLine(";");
        builder.AppendLine("        if (options.DefaultIgnoreCondition is global::SharpYaml.YamlIgnoreCondition.Always or global::SharpYaml.YamlIgnoreCondition.WhenWriting)");
        builder.AppendLine("        {");
        builder.AppendLine("            // Skip value ignored during serialization.");
        builder.AppendLine("        }");
        builder.AppendLine("        else if (options.DefaultIgnoreCondition == global::SharpYaml.YamlIgnoreCondition.WhenWritingNull)");
        builder.AppendLine("        {");
        EmitWriteMemberWithNullCheck(builder, member, indexByType, memberValueVar, nameVar, indent: "            ", sourceGenerationOptions);
        builder.AppendLine("        }");
        builder.AppendLine("        else if (options.DefaultIgnoreCondition == global::SharpYaml.YamlIgnoreCondition.WhenWritingDefault)");
        builder.AppendLine("        {");
        EmitWriteMemberWithDefaultCheck(builder, member, indexByType, memberValueVar, nameVar, indent: "            ", sourceGenerationOptions);
        builder.AppendLine("        }");
        builder.AppendLine("        else");
        builder.AppendLine("        {");
        EmitWriteMemberProperty(builder, member, indexByType, memberValueVar, nameVar, indent: "            ", sourceGenerationOptions);
        builder.AppendLine("        }");
    }

    private static void EmitWriteMemberWithKnownIgnoreCondition(
        StringBuilder builder,
        MemberModel member,
        Dictionary<ITypeSymbol, int> indexByType,
        string memberValueVar,
        string nameVar,
        int ignoreCondition,
        SourceGenerationOptionsModel sourceGenerationOptions)
    {
        switch (ignoreCondition)
        {
            case IgnoreAlways:
            case IgnoreWhenWriting:
                builder.AppendLine("        // Skip value ignored during serialization.");
                return;

            case IgnoreWhenWritingNull:
                builder.Append("        var ").Append(memberValueVar).Append(" = ").Append(member.AccessExpression).AppendLine(";");
                EmitWriteMemberWithNullCheck(builder, member, indexByType, memberValueVar, nameVar, indent: "        ", sourceGenerationOptions);
                return;

            case IgnoreWhenWritingDefault:
                builder.Append("        var ").Append(memberValueVar).Append(" = ").Append(member.AccessExpression).AppendLine(";");
                EmitWriteMemberWithDefaultCheck(builder, member, indexByType, memberValueVar, nameVar, indent: "        ", sourceGenerationOptions);
                return;

            default:
                builder.Append("        var ").Append(memberValueVar).Append(" = ").Append(member.AccessExpression).AppendLine(";");
                EmitWriteMemberProperty(builder, member, indexByType, memberValueVar, nameVar, indent: "        ", sourceGenerationOptions);
                return;
        }
    }

    private static void EmitWriteMemberWithNullCheck(
        StringBuilder builder,
        MemberModel member,
        Dictionary<ITypeSymbol, int> indexByType,
        string memberValueVar,
        string nameVar,
        string indent,
        SourceGenerationOptionsModel sourceGenerationOptions)
    {
        if (member.Type.IsReferenceType)
        {
            builder.Append(indent).Append("if (").Append(memberValueVar).AppendLine(" is null)");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    // Skip null value.");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).AppendLine("else");
            builder.Append(indent).AppendLine("{");
            EmitWriteMemberProperty(builder, member, indexByType, memberValueVar, nameVar, indent + "    ", sourceGenerationOptions);
            builder.Append(indent).AppendLine("}");
            return;
        }

        builder.Append(indent).AppendLine("// Value types are never null.");
        EmitWriteMemberProperty(builder, member, indexByType, memberValueVar, nameVar, indent, sourceGenerationOptions);
    }

    private static void EmitWriteMemberWithDefaultCheck(
        StringBuilder builder,
        MemberModel member,
        Dictionary<ITypeSymbol, int> indexByType,
        string memberValueVar,
        string nameVar,
        string indent,
        SourceGenerationOptionsModel sourceGenerationOptions)
    {
        builder.Append(indent).Append("if (global::System.Collections.Generic.EqualityComparer<").Append(member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).Append(">.Default.Equals(")
            .Append(memberValueVar).AppendLine(", default))");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).AppendLine("    // Skip default value.");
        builder.Append(indent).AppendLine("}");
        builder.Append(indent).AppendLine("else");
        builder.Append(indent).AppendLine("{");
        EmitWriteMemberProperty(builder, member, indexByType, memberValueVar, nameVar, indent + "    ", sourceGenerationOptions);
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitWriteMemberProperty(
        StringBuilder builder,
        MemberModel member,
        Dictionary<ITypeSymbol, int> indexByType,
        string memberValueVar,
        string nameVar,
        string indent,
        SourceGenerationOptionsModel sourceGenerationOptions)
    {
        builder.Append(indent).Append("var ").Append(nameVar).Append(" = ").Append(member.SerializedNameExpressionForWrite).AppendLine(";");
        builder.Append(indent).Append("if (discriminatorPropertyName is null || !global::System.String.Equals(").Append(nameVar).AppendLine(", discriminatorPropertyName, global::System.StringComparison.Ordinal))");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).Append("    writer.WritePropertyName(").Append(nameVar).AppendLine(");");
        EmitWriteMemberValueWithCustomConverter(builder, member, indexByType, valueExpression: memberValueVar, indent: indent + "    ", sourceGenerationOptions);
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitReadObjectCoreMethod(StringBuilder builder, int index, ITypeSymbol typeSymbol, string typeName, ImmutableArray<MemberModel> members, ExtensionDataMemberModel? extensionData, Dictionary<ITypeSymbol, int> indexByType, JsonNamingPolicy? propertyNamingPolicy, SourceGenerationOptionsModel sourceGenerationOptions)
    {
        var emitLifecycleCallbacks =
            typeSymbol is INamedTypeSymbol lifecycleType &&
            ((lifecycleType.TypeKind == TypeKind.Class && (!lifecycleType.IsSealed || ImplementsAnyYamlLifecycleCallback(lifecycleType))) ||
             (lifecycleType.TypeKind == TypeKind.Struct && ImplementsAnyYamlLifecycleCallback(lifecycleType)));
        var preferredObjectCreationHandling = typeSymbol is INamedTypeSymbol objectCreationType
            ? TryGetJsonObjectCreationHandlingOverride(objectCreationType) ?? GetPreferredObjectCreationHandling(sourceGenerationOptions)
            : GetPreferredObjectCreationHandling(sourceGenerationOptions);
        var unmappedMemberHandling = extensionData is null && typeSymbol is INamedTypeSymbol unmappedHandlingType
            ? TryGetJsonUnmappedMemberHandlingOverride(unmappedHandlingType) ?? GetUnmappedMemberHandling(sourceGenerationOptions)
            : extensionData is null ? GetUnmappedMemberHandling(sourceGenerationOptions) : null;
        var propertyNameComparerExpression = GetPropertyNameComparerExpression(sourceGenerationOptions);
        var propertyNameComparisonExpression = GetPropertyNameComparisonExpression(sourceGenerationOptions);
        var mergeEnabledExpression = GetMergeEnabledExpression(sourceGenerationOptions);
        var duplicateKeyHandling = GetDuplicateKeyHandling(sourceGenerationOptions);

        EmitKnownMemberNames(builder, index, members);

        builder.Append("    private static ").Append(typeName).Append(typeSymbol.IsReferenceType ? "?" : string.Empty).Append(" ReadObjectCore").Append(index)
            .AppendLine("(global::SharpYaml.Serialization.YamlReader reader, RuntimeCustomConverterCache runtimeConverters)");
        builder.AppendLine("    {");
        builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartMapping)");
        builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedMapping(reader);");
        builder.AppendLine("        }");
        builder.AppendLine("        var mappingStart = reader.Start;");

        if (typeSymbol is INamedTypeSymbol namedType && namedType.TypeKind == TypeKind.Class && namedType.IsAbstract)
        {
            builder.Append("        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowAbstractTypeWithoutDiscriminator(reader, typeof(").Append(typeName).AppendLine("));");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.IsReferenceType)
        {
            builder.AppendLine("        var instanceAnchor = reader.Anchor;");
        }

        if (typeSymbol is INamedTypeSymbol ctorType &&
            ctorType.TypeKind is TypeKind.Class or TypeKind.Struct &&
            !ctorType.IsAbstract)
        {
            if (!TrySelectDeserializationConstructor(ctorType, out var selectedConstructor, out var constructorError))
            {
                builder.Append("        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowNotSupported(reader, ").Append(ToLiteral(constructorError ?? "The generated YAML serializer does not support this type.")).AppendLine(");");
                builder.AppendLine("    }");
                return;
            }

            if (selectedConstructor is not null && !IsConstructorAccessibleFromGeneratedContext(selectedConstructor))
            {
                builder.Append("        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowNotSupported(reader, ").Append(ToLiteral("The generated YAML serializer only supports constructors that are accessible from generated code (public, internal, or protected internal).")).AppendLine(");");
                builder.AppendLine("    }");
                return;
            }

            if (selectedConstructor is not null &&
                (selectedConstructor.Parameters.Length != 0 ||
                 members.Any(static member => member.NeedsObjectInitializer) ||
                 extensionData is { IsInitOnly: true }))
            {
                EmitReadObjectCoreWithConstructor(builder, index, ctorType, typeName, selectedConstructor, members, extensionData, indexByType, emitLifecycleCallbacks, propertyNamingPolicy, unmappedMemberHandling, sourceGenerationOptions);
                builder.AppendLine("    }");
                return;
            }
        }

        var needsRuntimeOptions = propertyNameComparerExpression.Contains("options.", StringComparison.Ordinal) ||
            propertyNameComparisonExpression.Contains("options.", StringComparison.Ordinal) ||
            mergeEnabledExpression.Contains("options.", StringComparison.Ordinal) ||
            (duplicateKeyHandling is null && members.Any(static member => !member.IsIgnoredOnRead || TryGetDictionaryTypes(member.Type, out _, out _, out _))) ||
            preferredObjectCreationHandling is null ||
            (extensionData is null && unmappedMemberHandling is null);

        if (needsRuntimeOptions)
        {
            builder.AppendLine("        var options = reader.Options;");
        }

        builder.Append("        var instance = new ").Append(typeName).AppendLine("();");
        if (typeSymbol.IsReferenceType)
        {
            builder.AppendLine("        if (instanceAnchor is not null) { reader.RegisterAnchor(instanceAnchor, instance); }");
        }

        if (emitLifecycleCallbacks)
        {
            builder.AppendLine("        if (instance is global::SharpYaml.Serialization.IYamlOnDeserializing onDeserializing)");
            builder.AppendLine("        {");
            builder.AppendLine("            try");
            builder.AppendLine("            {");
            builder.AppendLine("                onDeserializing.OnDeserializing();");
            builder.AppendLine("            }");
            builder.AppendLine("            catch (global::System.Exception exception)");
            builder.AppendLine("            {");
            builder.Append("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowCallbackInvocationFailed(reader, typeof(").Append(typeName).AppendLine("), \"IYamlOnDeserializing.OnDeserializing\", exception);");
            builder.AppendLine("            }");
            builder.AppendLine("        }");
            builder.AppendLine();
        }

        if (extensionData is not null)
        {
            if (extensionData.Kind == ExtensionDataKind.Dictionary)
            {
                var valueTypeName = (extensionData.DictionaryValueType ?? throw new InvalidOperationException("Extension data dictionary value type is missing."))
                    .ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                builder.AppendLine("        void ReadAndStoreExtensionData(string extensionKey)");
                builder.AppendLine("        {");
                builder.Append("            var reported = reader.IsReportingUnmappedMembers ? ").Append(GetBeginUnmappedMemberExpression(typeName, index, "extensionKey", "instance")).AppendLine(" : null;");
                builder.Append("            var container = instance.").Append(extensionData.Symbol.Name).AppendLine(";");
                builder.AppendLine("            if (container is null)");
                builder.AppendLine("            {");
                builder.Append("                container = new global::System.Collections.Generic.Dictionary<string, ").Append(valueTypeName)
                    .Append(">(").Append(propertyNameComparerExpression).AppendLine(");");
                if (extensionData.CanAssign)
                {
                    builder.Append("                instance.").Append(extensionData.Symbol.Name).AppendLine(" = container;");
                }
                else
                {
                    builder.Append("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowNotSupported(reader, \"Extension data member '")
                        .Append(extensionData.Symbol.Name).Append("' could not be assigned.\");").AppendLine();
                }
                builder.AppendLine("            }");
                builder.Append("            var converter = reader.GetConverter(typeof(").Append(valueTypeName).AppendLine("));");
                builder.Append("            var extensionValue = (").Append(valueTypeName).Append(")converter.Read(reader, typeof(").Append(valueTypeName).AppendLine("));");
                builder.AppendLine("            container[extensionKey] = extensionValue;");
                builder.AppendLine("            if (reported is not null) { reader.CompleteExtensionDataMember(reported, extensionValue); }");
                builder.AppendLine("        }");
                builder.AppendLine();
            }
            else
            {
                builder.AppendLine("        void ReadAndStoreExtensionData(string extensionKey)");
                builder.AppendLine("        {");
                builder.Append("            var reported = reader.IsReportingUnmappedMembers ? ").Append(GetBeginUnmappedMemberExpression(typeName, index, "extensionKey", "instance")).AppendLine(" : null;");
                builder.Append("            var mapping = instance.").Append(extensionData.Symbol.Name).AppendLine(";");
                builder.AppendLine("            if (mapping is null)");
                builder.AppendLine("            {");
                builder.AppendLine("                mapping = new global::SharpYaml.Model.YamlMapping();");
                if (extensionData.CanAssign)
                {
                    builder.Append("                instance.").Append(extensionData.Symbol.Name).AppendLine(" = mapping;");
                }
                else
                {
                    builder.Append("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowNotSupported(reader, \"Extension data member '")
                        .Append(extensionData.Symbol.Name).Append("' could not be assigned.\");").AppendLine();
                }
                builder.AppendLine("            }");
                builder.AppendLine("            var converter = reader.GetConverter(typeof(global::SharpYaml.Model.YamlElement));");
                builder.AppendLine("            var extensionValue = (global::SharpYaml.Model.YamlElement?)converter.Read(reader, typeof(global::SharpYaml.Model.YamlElement));");
                builder.AppendLine("            var list = (global::System.Collections.Generic.IList<global::System.Collections.Generic.KeyValuePair<global::SharpYaml.Model.YamlElement, global::SharpYaml.Model.YamlElement?>>)mapping;");
                builder.AppendLine("            for (var i = 0; i < list.Count; i++)");
                builder.AppendLine("            {");
                builder.AppendLine("                var pair = list[i];");
                builder.AppendLine("                if (pair.Key is global::SharpYaml.Model.YamlValue keyValue && global::System.String.Equals(keyValue.Value, extensionKey, global::System.StringComparison.Ordinal))");
                builder.AppendLine("                {");
                builder.AppendLine("                    list[i] = new global::System.Collections.Generic.KeyValuePair<global::SharpYaml.Model.YamlElement, global::SharpYaml.Model.YamlElement?>(pair.Key, extensionValue);");
                builder.AppendLine("                    if (reported is not null) { reader.CompleteExtensionDataMember(reported, extensionValue); }");
                builder.AppendLine("                    return;");
                builder.AppendLine("                }");
                builder.AppendLine("            }");
                builder.AppendLine("            mapping.Add(new global::SharpYaml.Model.YamlValue(extensionKey), extensionValue);");
                builder.AppendLine("            if (reported is not null) { reader.CompleteExtensionDataMember(reported, extensionValue); }");
                builder.AppendLine("        }");
                builder.AppendLine();
            }
        }

        var requiredMembers = members.Where(static m => m.IsRequired && !m.IsIgnoredOnRead).ToArray();
        var readCandidates = members;
        for (var i = 0; i < requiredMembers.Length; i++)
        {
            builder.Append("        var __required").Append(index).Append("_").Append(requiredMembers[i].Symbol.Name).AppendLine(" = false;");
        }
        if (requiredMembers.Length != 0)
        {
            builder.AppendLine();
        }

        builder.Append("        var mergeEnabled = ").Append(mergeEnabledExpression).AppendLine(";");

        // One flag per member that a branch of ReadMember matches and reads, set when an explicit key matched it:
        // for duplicate detection, and to list the explicit keys once a merge key needs them.
        var seenMembers = new List<KeyValuePair<string, string>>();
        for (var i = 0; i < readCandidates.Length; i++)
        {
            if (!readCandidates[i].IsIgnoredOnRead)
            {
                var seenVar = $"__seen{index}_{i}";
                builder.Append("        var ").Append(seenVar).AppendLine(" = false;");
                seenMembers.Add(new KeyValuePair<string, string>(seenVar, readCandidates[i].SerializedNameExpressionForRead));
            }
        }

        EmitExplicitKeysDeclaration(builder, seenMembers, propertyNameComparerExpression);
        builder.AppendLine();
        // One member matcher shared by the main loop and by merged mappings, so the per-member readers are emitted once.
        // Only explicit keys take part in duplicate detection: a merged key never overrides an explicit one.
        builder.AppendLine("        void ReadMember(string key, bool isExplicitKey, in global::SharpYaml.Mark keyStart, in global::SharpYaml.Mark keyEnd)");
        builder.AppendLine("        {");
        builder.AppendLine("            var matched = false;");
        builder.AppendLine("            var valueTokenType = reader.TokenType;");
        builder.AppendLine("            var valueStart = reader.Start;");
        builder.AppendLine("            global::System.Type? valueType = null;");
        builder.AppendLine("            try");
        builder.AppendLine("            {");
        for (var memberIndex = 0; memberIndex < readCandidates.Length; memberIndex++)
        {
            var member = readCandidates[memberIndex];
            builder.Append("            if (!matched && global::System.String.Equals(key, ").Append(member.SerializedNameExpressionForRead)
                .Append(", ").Append(propertyNameComparisonExpression).Append("))");
            builder.AppendLine();
            builder.AppendLine("            {");
            builder.AppendLine("                matched = true;");
            if (member.IsIgnoredOnRead)
            {
                builder.AppendLine("                reader.Skip();");
                builder.AppendLine("            }");
                continue;
            }

            if (member.IsRequired)
            {
                builder.Append("                __required").Append(index).Append("_").Append(member.Symbol.Name).AppendLine(" = true;");
            }

            EmitMemberDuplicateKeyCheck(builder, duplicateKeyHandling, $"__seen{index}_{memberIndex}", indent: "                ");
            builder.Append("                valueType = typeof(").Append(member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).AppendLine(");");
            EmitReadObjectMemberValueWithObjectCreationHandling(
                builder,
                member,
                typeName,
                indexByType,
                extensionData is not null ? "ReadAndStoreExtensionData(key);" : "reader.Skip();",
                preferredObjectCreationHandling,
                sourceGenerationOptions);
            builder.AppendLine("            }");
        }

        builder.AppendLine("            }");
        builder.AppendLine("            catch (global::SharpYaml.YamlException exception) when (valueType is not null && CanRecoverInvalidValue(reader, exception, valueTokenType, valueStart))");
        builder.AppendLine("            {");
        builder.Append("                RecoverInvalidValue(reader, exception, typeof(").Append(typeName).AppendLine("), instance, key, valueType);");
        builder.AppendLine("                return;");
        builder.AppendLine("            }");

        builder.AppendLine("            if (!matched)");
        builder.AppendLine("            {");
        EmitUnmatchedExplicitKey(builder);
        if (extensionData is not null)
        {
            builder.AppendLine("                ReadAndStoreExtensionData(key);");
        }
        else
        {
            EmitHandleUnmatchedMember(builder, typeName, index, "key", "instance", unmappedMemberHandling, indent: "                ");
        }
        builder.AppendLine("            }");
        builder.AppendLine("        }");
        builder.AppendLine();
        builder.AppendLine("        reader.Read();");
        builder.AppendLine("        while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndMapping)");
        builder.AppendLine("        {");
        builder.AppendLine("            if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
        builder.AppendLine("            {");
        builder.AppendLine("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalarKey(reader);");
        builder.AppendLine("            }");
        builder.AppendLine("            var keyStart = reader.Start;");
        builder.AppendLine("            var keyEnd = reader.End;");
        builder.AppendLine("            var key = reader.ScalarValue ?? string.Empty;");
        builder.AppendLine("            var keyIsPlain = reader.ScalarStyle == global::SharpYaml.ScalarStyle.Plain;");
        builder.AppendLine("            reader.Read();");
        builder.AppendLine();
        builder.AppendLine("            if (mergeEnabled && global::System.String.Equals(key, \"<<\", global::System.StringComparison.Ordinal) && keyIsPlain)");
        builder.AppendLine("            {");
        builder.AppendLine("                foreach (var mergeKey in reader.ReadMergeKeys(mergeEnabled, explicitKeys ??= CreateExplicitKeys()))");
        builder.AppendLine("                {");
        builder.AppendLine("                    ReadMember(mergeKey, false, default, default);");
        builder.AppendLine("                }");
        builder.AppendLine("                continue;");
        builder.AppendLine("            }");
        builder.AppendLine();
        builder.AppendLine("            explicitKeys?.Add(key);");
        builder.AppendLine("            ReadMember(key, true, keyStart, keyEnd);");
        builder.AppendLine("        }");
        if (requiredMembers.Length != 0)
        {
            builder.AppendLine();
            builder.Append("        if (");
            for (var i = 0; i < requiredMembers.Length; i++)
            {
                if (i != 0)
                {
                    builder.Append(" || ");
                }
                builder.Append("!__required").Append(index).Append("_").Append(requiredMembers[i].Symbol.Name);
            }
            builder.AppendLine(")");
            builder.AppendLine("        {");
            builder.AppendLine("            var missing = new global::System.Collections.Generic.List<string>();");
            for (var i = 0; i < requiredMembers.Length; i++)
            {
                builder.Append("            if (!__required").Append(index).Append("_").Append(requiredMembers[i].Symbol.Name).AppendLine(")");
                builder.AppendLine("            {");
                builder.Append("                missing.Add(").Append(requiredMembers[i].SerializedNameExpressionForRead).AppendLine(");");
                builder.AppendLine("            }");
            }
            builder.Append("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowMissingRequiredMembers(reader, mappingStart, typeof(").Append(typeName).AppendLine("), missing);");
            builder.AppendLine("        }");
        }

        if (emitLifecycleCallbacks)
        {
            builder.AppendLine();
            builder.AppendLine("        if (instance is global::SharpYaml.Serialization.IYamlOnDeserialized onDeserialized)");
            builder.AppendLine("        {");
            builder.AppendLine("            try");
            builder.AppendLine("            {");
            builder.AppendLine("                onDeserialized.OnDeserialized();");
            builder.AppendLine("            }");
            builder.AppendLine("            catch (global::System.Exception exception)");
            builder.AppendLine("            {");
            builder.Append("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowCallbackInvocationFailed(reader, typeof(").Append(typeName).AppendLine("), \"IYamlOnDeserialized.OnDeserialized\", exception);");
            builder.AppendLine("            }");
            builder.AppendLine("        }");
            builder.AppendLine();
        }
        builder.AppendLine("        reader.Read();");
        builder.AppendLine("        return instance;");
        builder.AppendLine("    }");
    }

    // The names are only materialized when unmapped member reporting is enabled and a member is reported.
    private static void EmitKnownMemberNames(StringBuilder builder, int index, ImmutableArray<MemberModel> members)
    {
        builder.Append("    private static string[]? s_knownMemberNames").Append(index).AppendLine(";");
        builder.Append("    private static string[] KnownMemberNames").Append(index).Append(" => s_knownMemberNames").Append(index).AppendLine(" ??= new string[]");
        builder.AppendLine("    {");
        foreach (var member in members)
        {
            if (!member.IsIgnoredOnRead)
            {
                builder.Append("        ").Append(member.SerializedNameExpressionForRead).AppendLine(",");
            }
        }

        builder.AppendLine("    };");
        builder.AppendLine();
    }

    private static string GetBeginUnmappedMemberExpression(string typeName, int index, string keyExpression, string instanceExpression)
        => "reader.BeginUnmappedMember(typeof(" + typeName + "), KnownMemberNames" + index + ", " + keyExpression + ", " + instanceExpression + ")";

    private static void EmitHandleUnmatchedMember(
        StringBuilder builder,
        string typeName,
        int index,
        string keyExpression,
        string instanceExpression,
        string? unmappedMemberHandling,
        string indent)
    {
        // The discriminator of a polymorphic node stays in the buffered YAML: it is not an unmapped member of the derived type.
        if (string.Equals(unmappedMemberHandling, "Disallow", StringComparison.Ordinal))
        {
            builder.Append(indent).Append("if (!reader.IsDiscriminatorMember(").Append(keyExpression).AppendLine("))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).Append("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowUnmappedMember(reader, typeof(").Append(typeName).Append("), ").Append(keyExpression).AppendLine(");");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).AppendLine("reader.Skip();");
            return;
        }

        if (unmappedMemberHandling is null)
        {
            builder.Append(indent).Append("if (options.UnmappedMemberHandling == global::System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow && !reader.IsDiscriminatorMember(").Append(keyExpression).AppendLine("))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).Append("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowUnmappedMember(reader, typeof(").Append(typeName).Append("), ").Append(keyExpression).AppendLine(");");
            builder.Append(indent).AppendLine("}");
        }

        builder.Append(indent).AppendLine("if (reader.IsReportingUnmappedMembers)");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).Append("    reader.ReadUnmappedMember(").Append(GetBeginUnmappedMemberExpression(typeName, index, keyExpression, instanceExpression)).AppendLine(");");
        builder.Append(indent).AppendLine("}");
        builder.Append(indent).AppendLine("else");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).AppendLine("    reader.Skip();");
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitReadObjectCoreWithConstructor(
        StringBuilder builder,
        int index,
        INamedTypeSymbol typeSymbol,
        string typeName,
        IMethodSymbol constructor,
        ImmutableArray<MemberModel> members,
        ExtensionDataMemberModel? extensionData,
        Dictionary<ITypeSymbol, int> indexByType,
        bool emitLifecycleCallbacks,
        JsonNamingPolicy? propertyNamingPolicy,
        string? unmappedMemberHandling,
        SourceGenerationOptionsModel sourceGenerationOptions)
    {
        var propertyNameComparerExpression = GetPropertyNameComparerExpression(sourceGenerationOptions);
        var propertyNameComparisonExpression = GetPropertyNameComparisonExpression(sourceGenerationOptions);
        var mergeEnabledExpression = GetMergeEnabledExpression(sourceGenerationOptions);
        var duplicateKeyHandling = GetDuplicateKeyHandling(sourceGenerationOptions);

        // Map constructor parameters to member YAML names when possible (STJ-like binding rules).
        var parameters = constructor.Parameters;
        var ctorBoundMembers = new HashSet<ISymbol>(SymbolEqualityComparer.Default);

        var parameterYamlNameExpressions = new string[parameters.Length];
        var parameterValueVarNames = new string[parameters.Length];
        var parameterSeenVarNames = new string[parameters.Length];

        for (var i = 0; i < parameters.Length; i++)
        {
            var parameter = parameters[i];
            var parameterName = parameter.Name ?? throw new InvalidOperationException("Constructor parameter name was not available.");

            MemberModel? matchedMember = null;
            for (var m = 0; m < members.Length; m++)
            {
                if (string.Equals(members[m].Symbol.Name, parameterName, StringComparison.OrdinalIgnoreCase))
                {
                    matchedMember = members[m];
                    break;
                }
            }

            if (matchedMember is not null)
            {
                ctorBoundMembers.Add(matchedMember.Symbol);
                parameterYamlNameExpressions[i] = matchedMember.SerializedNameExpressionForRead;
            }
            else
            {
                parameterYamlNameExpressions[i] = ToLiteral(ApplyNamingPolicy(parameterName, propertyNamingPolicy));
            }

            parameterValueVarNames[i] = $"__ctor{index}_{parameterName}";
            parameterSeenVarNames[i] = $"__ctor{index}_{parameterName}_seen";
        }

        var requiredMembers = members.Where(static m => m.IsRequired && !m.IsIgnoredOnRead).ToArray();
        var readIgnoredMembers = members.Where(static m => m.IsIgnoredOnRead).ToArray();
        var requiredVarBySymbol = new Dictionary<ISymbol, string>(requiredMembers.Length, SymbolEqualityComparer.Default);
        for (var i = 0; i < requiredMembers.Length; i++)
        {
            requiredVarBySymbol[requiredMembers[i].Symbol] = $"__required{index}_{requiredMembers[i].Symbol.Name}";
        }

        // Buffer writable members that are not constructor-bound. Init-only members are applied in the object initializer
        // when the instance is created, while mutable members are assigned afterwards.
        var bufferedMembers = members
            .Where(m => !m.IsIgnoredOnRead && IsWritableMember(m.Symbol) && !ctorBoundMembers.Contains(m.Symbol))
            .ToArray();
        var initializerMembers = bufferedMembers.Where(static m => m.NeedsObjectInitializer).ToArray();
        var postCreateBufferedMembers = bufferedMembers.Where(static m => !m.NeedsObjectInitializer).ToArray();
        var useObjectInitializer = initializerMembers.Length != 0 || extensionData is { IsInitOnly: true };
        var pureInitOnlyMembers = initializerMembers.Where(static m => m.IsInitOnly && !m.IsRequiredKeyword).ToArray();
        var requiredKeywordInitMembers = initializerMembers.Where(static m => m.IsRequiredKeyword).ToArray();
        var needsDefaults = pureInitOnlyMembers.Length != 0 || extensionData is { IsInitOnly: true };
        var initOnlyExtensionDataValueVarName = extensionData is { IsInitOnly: true } ? $"__extensionData{index}" : null;

        var bufferedMemberValueVarNames = new Dictionary<ISymbol, string>(bufferedMembers.Length, SymbolEqualityComparer.Default);
        var bufferedMemberSeenVarNames = new Dictionary<ISymbol, string>(bufferedMembers.Length, SymbolEqualityComparer.Default);

        for (var i = 0; i < bufferedMembers.Length; i++)
        {
            var member = bufferedMembers[i];
            bufferedMemberValueVarNames[member.Symbol] = $"__member{index}_{member.Symbol.Name}";
            bufferedMemberSeenVarNames[member.Symbol] = $"__member{index}_{member.Symbol.Name}_seen";
        }

        // Parameters
        for (var i = 0; i < parameters.Length; i++)
        {
            var parameterTypeName = parameters[i].Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append("        var ").Append(parameterValueVarNames[i]).Append(" = default(").Append(parameterTypeName).AppendLine(");");
            builder.Append("        var ").Append(parameterSeenVarNames[i]).AppendLine(" = false;");
        }

        // Buffered members
        for (var i = 0; i < bufferedMembers.Length; i++)
        {
            var member = bufferedMembers[i];
            var memberTypeName = member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append("        var ").Append(bufferedMemberValueVarNames[member.Symbol]).Append(" = default(").Append(memberTypeName).AppendLine(");");
            builder.Append("        var ").Append(bufferedMemberSeenVarNames[member.Symbol]).AppendLine(" = false;");
        }

        // Required members
        for (var i = 0; i < requiredMembers.Length; i++)
        {
            builder.Append("        var ").Append(requiredVarBySymbol[requiredMembers[i].Symbol]).AppendLine(" = false;");
        }

        if (extensionData is not null)
        {
            builder.AppendLine();

            if (extensionData.Kind == ExtensionDataKind.Dictionary)
            {
                var valueTypeName = (extensionData.DictionaryValueType ?? throw new InvalidOperationException("Extension data dictionary value type is missing."))
                    .ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

                builder.Append("        global::System.Collections.Generic.List<global::System.Collections.Generic.KeyValuePair<string, ").Append(valueTypeName).AppendLine(">>? extensionEntries = null;");
                builder.AppendLine("        void BufferExtensionData(string extensionKey)");
                builder.AppendLine("        {");
                builder.Append("            var reported = reader.IsReportingUnmappedMembers ? ").Append(GetBeginUnmappedMemberExpression(typeName, index, "extensionKey", "null")).AppendLine(" : null;");
                builder.AppendLine("            extensionEntries ??= new global::System.Collections.Generic.List<global::System.Collections.Generic.KeyValuePair<string, " + valueTypeName + ">>();");
                builder.Append("            var converter = reader.GetConverter(typeof(").Append(valueTypeName).AppendLine("));");
                builder.Append("            var extensionValue = (").Append(valueTypeName).Append(")converter.Read(reader, typeof(").Append(valueTypeName).AppendLine("));");
                builder.AppendLine("            extensionEntries.Add(new global::System.Collections.Generic.KeyValuePair<string, " + valueTypeName + ">(extensionKey, extensionValue));");
                builder.AppendLine("            if (reported is not null) { reader.CompleteExtensionDataMember(reported, extensionValue); }");
                builder.AppendLine("        }");
            }
            else
            {
                builder.AppendLine("        global::System.Collections.Generic.List<global::System.Collections.Generic.KeyValuePair<string, global::SharpYaml.Model.YamlElement?>>? extensionEntries = null;");
                builder.AppendLine("        void BufferExtensionData(string extensionKey)");
                builder.AppendLine("        {");
                builder.Append("            var reported = reader.IsReportingUnmappedMembers ? ").Append(GetBeginUnmappedMemberExpression(typeName, index, "extensionKey", "null")).AppendLine(" : null;");
                builder.AppendLine("            extensionEntries ??= new global::System.Collections.Generic.List<global::System.Collections.Generic.KeyValuePair<string, global::SharpYaml.Model.YamlElement?>>();");
                builder.AppendLine("            var converter = reader.GetConverter(typeof(global::SharpYaml.Model.YamlElement));");
                builder.AppendLine("            var extensionValue = (global::SharpYaml.Model.YamlElement?)converter.Read(reader, typeof(global::SharpYaml.Model.YamlElement));");
                builder.AppendLine("            extensionEntries.Add(new global::System.Collections.Generic.KeyValuePair<string, global::SharpYaml.Model.YamlElement?>(extensionKey, extensionValue));");
                builder.AppendLine("            if (reported is not null) { reader.CompleteExtensionDataMember(reported, extensionValue); }");
                builder.AppendLine("        }");
            }
        }

        if (propertyNameComparerExpression.Contains("options.", StringComparison.Ordinal) ||
            propertyNameComparisonExpression.Contains("options.", StringComparison.Ordinal) ||
            mergeEnabledExpression.Contains("options.", StringComparison.Ordinal) ||
            duplicateKeyHandling is null ||
            (extensionData is null && unmappedMemberHandling is null))
        {
            builder.AppendLine("        var options = reader.Options;");
            builder.AppendLine();
        }

        builder.AppendLine();
        builder.Append("        var mergeEnabled = ").Append(mergeEnabledExpression).AppendLine(";");

        // One flag per key that a branch of ReadMember matches and reads, set when an explicit key matched it: for
        // duplicate detection, and to list the explicit keys once a merge key needs them.
        var requiredReadOnlyMembers = requiredMembers.Where(m => !IsWritableMember(m.Symbol) && !ctorBoundMembers.Contains(m.Symbol)).ToArray();
        var seenMembers = new List<KeyValuePair<string, string>>();
        for (var i = 0; i < parameters.Length; i++)
        {
            seenMembers.Add(new KeyValuePair<string, string>($"__seen{index}_p{i}", parameterYamlNameExpressions[i]));
        }

        for (var i = 0; i < bufferedMembers.Length; i++)
        {
            seenMembers.Add(new KeyValuePair<string, string>($"__seen{index}_m{i}", bufferedMembers[i].SerializedNameExpressionForRead));
        }

        for (var i = 0; i < requiredReadOnlyMembers.Length; i++)
        {
            seenMembers.Add(new KeyValuePair<string, string>($"__seen{index}_r{i}", requiredReadOnlyMembers[i].SerializedNameExpressionForRead));
        }

        foreach (var seenMember in seenMembers)
        {
            builder.Append("        var ").Append(seenMember.Key).AppendLine(" = false;");
        }

        EmitExplicitKeysDeclaration(builder, seenMembers, propertyNameComparerExpression);
        builder.AppendLine();
        // One member matcher shared by the main loop and by merged mappings, so the per-member readers are emitted once.
        // Only explicit keys take part in duplicate detection: a merged key never overrides an explicit one.
        builder.AppendLine("        void ReadMember(string key, bool isExplicitKey, in global::SharpYaml.Mark keyStart, in global::SharpYaml.Mark keyEnd)");
        builder.AppendLine("        {");
        builder.AppendLine("            var matched = false;");
        builder.AppendLine("            var valueTokenType = reader.TokenType;");
        builder.AppendLine("            var valueStart = reader.Start;");
        builder.AppendLine("            global::System.Type? valueType = null;");
        builder.AppendLine("            try");
        builder.AppendLine("            {");

        // Read-ignored members are matched before constructor parameters so they are skipped, not captured as extension data.
        for (var i = 0; i < readIgnoredMembers.Length; i++)
        {
            var member = readIgnoredMembers[i];
            builder.Append("            if (!matched && global::System.String.Equals(key, ").Append(member.SerializedNameExpressionForRead)
                .Append(", ").Append(propertyNameComparisonExpression).Append("))");
            builder.AppendLine();
            builder.AppendLine("            {");
            builder.AppendLine("                matched = true;");
            builder.AppendLine("                reader.Skip();");
            builder.AppendLine("            }");
        }

        // Constructor parameters first.
        for (var i = 0; i < parameters.Length; i++)
        {
            var parameter = parameters[i];
            var parameterName = parameter.Name ?? string.Empty;

            builder.Append("            if (!matched && global::System.String.Equals(key, ").Append(parameterYamlNameExpressions[i])
                .Append(", ").Append(propertyNameComparisonExpression).Append("))");
            builder.AppendLine();
            builder.AppendLine("            {");
            builder.AppendLine("                matched = true;");
            if (requiredMembers.Length != 0)
            {
                // If the parameter binds to a required member, mark it as seen.
                for (var m = 0; m < members.Length; m++)
                {
                    var member = members[m];
                    if (!member.IsRequired)
                    {
                        continue;
                    }

                    if (string.Equals(member.Symbol.Name, parameterName, StringComparison.OrdinalIgnoreCase) &&
                        requiredVarBySymbol.TryGetValue(member.Symbol, out var requiredVar))
                    {
                        builder.Append("                ").Append(requiredVar).AppendLine(" = true;");
                    }
                }
            }

            var tmpVar = $"__ctor{index}_tmp{i}";
            EmitMemberDuplicateKeyCheck(builder, duplicateKeyHandling, $"__seen{index}_p{i}", indent: "                ");
            builder.Append("                valueType = typeof(").Append(parameter.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).AppendLine(");");
            EmitReadKnownType(builder, sourceGenerationOptions, parameter.Type, indexByType, tmpVar, indent: "                ");
            builder.Append("                ").Append(parameterValueVarNames[i]).Append(" = ").Append(tmpVar).AppendLine(";");
            builder.Append("                ").Append(parameterSeenVarNames[i]).AppendLine(" = true;");
            builder.AppendLine("            }");
        }

        // Buffered writable members next.
        for (var i = 0; i < bufferedMembers.Length; i++)
        {
            var member = bufferedMembers[i];
            var localValueVar = bufferedMemberValueVarNames[member.Symbol];
            var localSeenVar = bufferedMemberSeenVarNames[member.Symbol];

            var localModel = new MemberModel(
                member.Symbol,
                member.Type,
                member.SerializedNameExpressionForRead,
                member.SerializedNameExpressionForWrite,
                member.AccessExpression,
                rhs => localValueVar + " = " + rhs,
                member.IgnoreCondition,
                member.AttributeConverterTypeName,
                member.ObjectCreationHandling,
                member.BlockSequenceMappingStyle,
                member.BlockSequenceSequenceStyle,
                member.IsRequired,
                member.IsIgnoredOnRead,
                member.IsInitOnly,
                member.IsRequiredKeyword);

            builder.Append("            if (!matched && global::System.String.Equals(key, ").Append(member.SerializedNameExpressionForRead)
                .Append(", ").Append(propertyNameComparisonExpression).Append("))");
            builder.AppendLine();
            builder.AppendLine("            {");
            builder.AppendLine("                matched = true;");
            if (member.IsRequired && requiredVarBySymbol.TryGetValue(member.Symbol, out var requiredVar))
            {
                builder.Append("                ").Append(requiredVar).AppendLine(" = true;");
            }
            EmitMemberDuplicateKeyCheck(builder, duplicateKeyHandling, $"__seen{index}_m{i}", indent: "                ");
            builder.Append("                valueType = typeof(").Append(member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).AppendLine(");");
            EmitReadMemberValueWithCustomConverter(builder, localModel, indexByType, sourceGenerationOptions);
            builder.Append("                ").Append(localSeenVar).AppendLine(" = true;");
            builder.AppendLine("            }");
        }

        // Required read-only members (non-writable and not constructor-bound).
        for (var i = 0; i < requiredReadOnlyMembers.Length; i++)
        {
            var member = requiredReadOnlyMembers[i];
            builder.Append("            if (!matched && global::System.String.Equals(key, ").Append(member.SerializedNameExpressionForRead)
                .Append(", ").Append(propertyNameComparisonExpression).Append("))");
            builder.AppendLine();
            builder.AppendLine("            {");
            builder.AppendLine("                matched = true;");
            builder.Append("                ").Append(requiredVarBySymbol[member.Symbol]).AppendLine(" = true;");
            EmitMemberDuplicateKeyCheck(builder, duplicateKeyHandling, $"__seen{index}_r{i}", indent: "                ");
            if (extensionData is not null)
            {
                builder.AppendLine("                BufferExtensionData(key);");
            }
            else
            {
                builder.AppendLine("                reader.Skip();");
            }
            builder.AppendLine("            }");
        }

        builder.AppendLine("            }");
        builder.AppendLine("            catch (global::SharpYaml.YamlException exception) when (valueType is not null && CanRecoverInvalidValue(reader, exception, valueTokenType, valueStart))");
        builder.AppendLine("            {");
        builder.Append("                RecoverInvalidValue(reader, exception, typeof(").Append(typeName).AppendLine("), null, key, valueType);");
        builder.AppendLine("                return;");
        builder.AppendLine("            }");

        builder.AppendLine("            if (!matched)");
        builder.AppendLine("            {");
        EmitUnmatchedExplicitKey(builder);
        if (extensionData is not null)
        {
            builder.AppendLine("                BufferExtensionData(key);");
        }
        else
        {
            EmitHandleUnmatchedMember(builder, typeName, index, "key", "null", unmappedMemberHandling, indent: "                ");
        }
        builder.AppendLine("            }");
        builder.AppendLine("        }");
        builder.AppendLine();
        builder.AppendLine("        reader.Read();");
        builder.AppendLine("        while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndMapping)");
        builder.AppendLine("        {");
        builder.AppendLine("            if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
        builder.AppendLine("            {");
        builder.AppendLine("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalarKey(reader);");
        builder.AppendLine("            }");
        builder.AppendLine("            var keyStart = reader.Start;");
        builder.AppendLine("            var keyEnd = reader.End;");
        builder.AppendLine("            var key = reader.ScalarValue ?? string.Empty;");
        builder.AppendLine("            var keyIsPlain = reader.ScalarStyle == global::SharpYaml.ScalarStyle.Plain;");
        builder.AppendLine("            reader.Read();");
        builder.AppendLine();
        builder.AppendLine("            if (mergeEnabled && global::System.String.Equals(key, \"<<\", global::System.StringComparison.Ordinal) && keyIsPlain)");
        builder.AppendLine("            {");
        builder.AppendLine("                foreach (var mergeKey in reader.ReadMergeKeys(mergeEnabled, explicitKeys ??= CreateExplicitKeys()))");
        builder.AppendLine("                {");
        builder.AppendLine("                    ReadMember(mergeKey, false, default, default);");
        builder.AppendLine("                }");
        builder.AppendLine("                continue;");
        builder.AppendLine("            }");
        builder.AppendLine();
        builder.AppendLine("            explicitKeys?.Add(key);");
        builder.AppendLine("            ReadMember(key, true, keyStart, keyEnd);");
        builder.AppendLine("        }");

        builder.AppendLine();

        // Ensure all constructor parameters are satisfied.
        for (var i = 0; i < parameters.Length; i++)
        {
            var parameter = parameters[i];
            if (parameter.HasExplicitDefaultValue)
            {
                var defaultExpr = GetOptionalParameterDefaultValueExpression(parameter);
                builder.Append("        if (!").Append(parameterSeenVarNames[i]).AppendLine(")");
                builder.AppendLine("        {");
                builder.Append("            ").Append(parameterValueVarNames[i]).Append(" = ").Append(defaultExpr).AppendLine(";");
                builder.AppendLine("        }");
            }
            else
            {
                builder.Append("        if (!").Append(parameterSeenVarNames[i]).AppendLine(")");
                builder.AppendLine("        {");
                builder.Append("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowMissingRequiredConstructorParameter(reader, mappingStart, typeof(").Append(typeName).Append("), ").Append(ToLiteral(parameter.Name ?? string.Empty)).AppendLine(");");
                builder.AppendLine("        }");
            }
        }

        builder.AppendLine();
        if (useObjectInitializer)
        {
            if (needsDefaults)
            {
                builder.Append("        var __defaults").Append(index).Append(" = default(").Append(typeName);
                if (typeSymbol.IsReferenceType)
                {
                    builder.Append('?');
                }

                builder.AppendLine(");");
            }

            if (extensionData is { IsInitOnly: true })
            {
                EmitDefaultsConstruction(builder, index, typeName, parameters, parameterValueVarNames, requiredKeywordInitMembers, "        ");
            }
            else if (pureInitOnlyMembers.Length != 0)
            {
                builder.Append("        if (");
                for (var i = 0; i < pureInitOnlyMembers.Length; i++)
                {
                    if (i != 0)
                    {
                        builder.Append(" || ");
                    }

                    builder.Append('!').Append(bufferedMemberSeenVarNames[pureInitOnlyMembers[i].Symbol]);
                }

                builder.AppendLine(")");
                builder.AppendLine("        {");
                EmitDefaultsConstruction(builder, index, typeName, parameters, parameterValueVarNames, requiredKeywordInitMembers, "            ");
                builder.AppendLine("        }");
            }

            if (extensionData is { IsInitOnly: true } initOnlyExtensionData)
            {
                builder.Append("        var ").Append(initOnlyExtensionDataValueVarName).Append(" = __defaults").Append(index);
                if (typeSymbol.IsReferenceType)
                {
                    builder.Append('!');
                }

                builder.Append('.').Append(initOnlyExtensionData.Symbol.Name).AppendLine(";");
                builder.AppendLine("        if (extensionEntries is not null && extensionEntries.Count != 0)");
                builder.AppendLine("        {");
                if (initOnlyExtensionData.Kind == ExtensionDataKind.Dictionary)
                {
                    var valueTypeName = (initOnlyExtensionData.DictionaryValueType ?? throw new InvalidOperationException("Extension data dictionary value type is missing."))
                        .ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

                    builder.Append("            var container = ").Append(initOnlyExtensionDataValueVarName).AppendLine(";");
                    builder.AppendLine("            if (container is null)");
                    builder.AppendLine("            {");
                    builder.Append("                container = new global::System.Collections.Generic.Dictionary<string, ").Append(valueTypeName)
                        .Append(">(").Append(propertyNameComparerExpression).AppendLine(");");
                    builder.Append("                ").Append(initOnlyExtensionDataValueVarName).AppendLine(" = container;");
                    builder.AppendLine("            }");
                    builder.AppendLine("            for (var i = 0; i < extensionEntries.Count; i++)");
                    builder.AppendLine("            {");
                    builder.AppendLine("                var entry = extensionEntries[i];");
                    builder.AppendLine("                container[entry.Key] = entry.Value;");
                    builder.AppendLine("            }");
                }
                else
                {
                    builder.Append("            var mapping = ").Append(initOnlyExtensionDataValueVarName).AppendLine(";");
                    builder.AppendLine("            if (mapping is null)");
                    builder.AppendLine("            {");
                    builder.AppendLine("                mapping = new global::SharpYaml.Model.YamlMapping();");
                    builder.Append("                ").Append(initOnlyExtensionDataValueVarName).AppendLine(" = mapping;");
                    builder.AppendLine("            }");
                    builder.AppendLine("            var list = (global::System.Collections.Generic.IList<global::System.Collections.Generic.KeyValuePair<global::SharpYaml.Model.YamlElement, global::SharpYaml.Model.YamlElement?>>)mapping;");
                    builder.AppendLine("            for (var entryIndex = 0; entryIndex < extensionEntries.Count; entryIndex++)");
                    builder.AppendLine("            {");
                    builder.AppendLine("                var entry = extensionEntries[entryIndex];");
                    builder.AppendLine("                var extensionKey = entry.Key;");
                    builder.AppendLine("                var extensionValue = entry.Value;");
                    builder.AppendLine("                var replaced = false;");
                    builder.AppendLine("                for (var i = 0; i < list.Count; i++)");
                    builder.AppendLine("                {");
                    builder.AppendLine("                    var pair = list[i];");
                    builder.AppendLine("                    if (pair.Key is global::SharpYaml.Model.YamlValue keyValue && global::System.String.Equals(keyValue.Value, extensionKey, global::System.StringComparison.Ordinal))");
                    builder.AppendLine("                    {");
                    builder.AppendLine("                        list[i] = new global::System.Collections.Generic.KeyValuePair<global::SharpYaml.Model.YamlElement, global::SharpYaml.Model.YamlElement?>(pair.Key, extensionValue);");
                    builder.AppendLine("                        replaced = true;");
                    builder.AppendLine("                        break;");
                    builder.AppendLine("                    }");
                    builder.AppendLine("                }");
                    builder.AppendLine("                if (!replaced)");
                    builder.AppendLine("                {");
                    builder.AppendLine("                    mapping.Add(new global::SharpYaml.Model.YamlValue(extensionKey), extensionValue);");
                    builder.AppendLine("                }");
                    builder.AppendLine("            }");
                }

                builder.AppendLine("        }");
            }

            builder.AppendLine();
        }

        builder.Append("        var instance = new ").Append(typeName).Append('(');
        for (var i = 0; i < parameters.Length; i++)
        {
            if (i != 0)
            {
                builder.Append(", ");
            }
            builder.Append(parameterValueVarNames[i]);
        }

        if (!useObjectInitializer)
        {
            builder.AppendLine(");");
        }
        else
        {
            builder.AppendLine(")");
            builder.AppendLine("        {");
            for (var i = 0; i < initializerMembers.Length; i++)
            {
                var member = initializerMembers[i];
                var seenVar = bufferedMemberSeenVarNames[member.Symbol];
                var valueVar = bufferedMemberValueVarNames[member.Symbol];

                builder.Append("            ").Append(member.Symbol.Name).Append(" = ").Append(seenVar).Append(" ? ").Append(valueVar);
                if (member.IsRequiredKeyword)
                {
                    // Required-keyword members: if not seen, the required-member validation
                    // will throw before this value is observed. Use default! as a safe placeholder.
                    builder.Append(" : default!");
                }
                else
                {
                    builder.Append(" : __defaults").Append(index);
                    if (typeSymbol.IsReferenceType)
                    {
                        builder.Append('!');
                    }

                    builder.Append('.').Append(member.Symbol.Name);
                }

                builder.AppendLine(",");
            }

            if (extensionData is { IsInitOnly: true } initOnlyExtensionData)
            {
                builder.Append("            ").Append(initOnlyExtensionData.Symbol.Name).Append(" = ").Append(initOnlyExtensionDataValueVarName).AppendLine(",");
            }

            builder.AppendLine("        };");
        }

        if (typeSymbol.IsReferenceType)
        {
            builder.AppendLine("        if (instanceAnchor is not null) { reader.RegisterAnchor(instanceAnchor, instance); }");
        }

        if (emitLifecycleCallbacks)
        {
            builder.AppendLine();
            builder.AppendLine("        if (instance is global::SharpYaml.Serialization.IYamlOnDeserializing onDeserializing)");
            builder.AppendLine("        {");
            builder.AppendLine("            try");
            builder.AppendLine("            {");
            builder.AppendLine("                onDeserializing.OnDeserializing();");
            builder.AppendLine("            }");
            builder.AppendLine("            catch (global::System.Exception exception)");
            builder.AppendLine("            {");
            builder.Append("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowCallbackInvocationFailed(reader, typeof(").Append(typeName).AppendLine("), \"IYamlOnDeserializing.OnDeserializing\", exception);");
            builder.AppendLine("            }");
            builder.AppendLine("        }");
        }

        // Apply buffered writable members.
        for (var i = 0; i < postCreateBufferedMembers.Length; i++)
        {
            var member = postCreateBufferedMembers[i];
            var localValueVar = bufferedMemberValueVarNames[member.Symbol];
            var localSeenVar = bufferedMemberSeenVarNames[member.Symbol];
            builder.AppendLine();
            builder.Append("        if (").Append(localSeenVar).AppendLine(")");
            builder.AppendLine("        {");
            builder.Append("            ").Append(member.AssignExpression(localValueVar)).AppendLine(";");
            builder.AppendLine("        }");
        }

        // Apply buffered extension entries.
        if (extensionData is not null && !extensionData.IsInitOnly)
        {
            builder.AppendLine();
            builder.AppendLine("        if (extensionEntries is not null)");
            builder.AppendLine("        {");
            if (extensionData.Kind == ExtensionDataKind.Dictionary)
            {
                var valueTypeName = (extensionData.DictionaryValueType ?? throw new InvalidOperationException("Extension data dictionary value type is missing."))
                    .ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

                builder.Append("            var container = instance.").Append(extensionData.Symbol.Name).AppendLine(";");
                builder.AppendLine("            if (container is null)");
                builder.AppendLine("            {");
                builder.Append("                container = new global::System.Collections.Generic.Dictionary<string, ").Append(valueTypeName)
                    .Append(">(").Append(propertyNameComparerExpression).AppendLine(");");
                if (extensionData.CanAssign)
                {
                    builder.Append("                instance.").Append(extensionData.Symbol.Name).AppendLine(" = container;");
                }
                else
                {
                    builder.Append("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowNotSupported(reader, \"Extension data member '")
                        .Append(extensionData.Symbol.Name).Append("' could not be assigned.\");").AppendLine();
                }
                builder.AppendLine("            }");
                builder.AppendLine("            for (var i = 0; i < extensionEntries.Count; i++)");
                builder.AppendLine("            {");
                builder.AppendLine("                var entry = extensionEntries[i];");
                builder.AppendLine("                container[entry.Key] = entry.Value;");
                builder.AppendLine("            }");
            }
            else
            {
                builder.Append("            var mapping = instance.").Append(extensionData.Symbol.Name).AppendLine(";");
                builder.AppendLine("            if (mapping is null)");
                builder.AppendLine("            {");
                builder.AppendLine("                mapping = new global::SharpYaml.Model.YamlMapping();");
                if (extensionData.CanAssign)
                {
                    builder.Append("                instance.").Append(extensionData.Symbol.Name).AppendLine(" = mapping;");
                }
                else
                {
                    builder.Append("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowNotSupported(reader, \"Extension data member '")
                        .Append(extensionData.Symbol.Name).Append("' could not be assigned.\");").AppendLine();
                }
                builder.AppendLine("            }");
                builder.AppendLine("            var list = (global::System.Collections.Generic.IList<global::System.Collections.Generic.KeyValuePair<global::SharpYaml.Model.YamlElement, global::SharpYaml.Model.YamlElement?>>)mapping;");
                builder.AppendLine("            for (var entryIndex = 0; entryIndex < extensionEntries.Count; entryIndex++)");
                builder.AppendLine("            {");
                builder.AppendLine("                var entry = extensionEntries[entryIndex];");
                builder.AppendLine("                var extensionKey = entry.Key;");
                builder.AppendLine("                var extensionValue = entry.Value;");
                builder.AppendLine("                var replaced = false;");
                builder.AppendLine("                for (var i = 0; i < list.Count; i++)");
                builder.AppendLine("                {");
                builder.AppendLine("                    var pair = list[i];");
                builder.AppendLine("                    if (pair.Key is global::SharpYaml.Model.YamlValue keyValue && global::System.String.Equals(keyValue.Value, extensionKey, global::System.StringComparison.Ordinal))");
                builder.AppendLine("                    {");
                builder.AppendLine("                        list[i] = new global::System.Collections.Generic.KeyValuePair<global::SharpYaml.Model.YamlElement, global::SharpYaml.Model.YamlElement?>(pair.Key, extensionValue);");
                builder.AppendLine("                        replaced = true;");
                builder.AppendLine("                        break;");
                builder.AppendLine("                    }");
                builder.AppendLine("                }");
                builder.AppendLine("                if (!replaced)");
                builder.AppendLine("                {");
                builder.AppendLine("                    mapping.Add(new global::SharpYaml.Model.YamlValue(extensionKey), extensionValue);");
                builder.AppendLine("                }");
                builder.AppendLine("            }");
            }
            builder.AppendLine("        }");
        }

        // Required member checks.
        if (requiredMembers.Length != 0)
        {
            builder.AppendLine();
            builder.Append("        if (");
            for (var i = 0; i < requiredMembers.Length; i++)
            {
                if (i != 0)
                {
                    builder.Append(" || ");
                }
                builder.Append("!").Append(requiredVarBySymbol[requiredMembers[i].Symbol]);
            }
            builder.AppendLine(")");
            builder.AppendLine("        {");
            builder.AppendLine("            var missing = new global::System.Collections.Generic.List<string>();");
            for (var i = 0; i < requiredMembers.Length; i++)
            {
                var requiredVar = requiredVarBySymbol[requiredMembers[i].Symbol];
                builder.Append("            if (!").Append(requiredVar).AppendLine(")");
                builder.AppendLine("            {");
                builder.Append("                missing.Add(").Append(requiredMembers[i].SerializedNameExpressionForRead).AppendLine(");");
                builder.AppendLine("            }");
            }
            builder.Append("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowMissingRequiredMembers(reader, mappingStart, typeof(").Append(typeName).AppendLine("), missing);");
            builder.AppendLine("        }");
        }

        if (emitLifecycleCallbacks)
        {
            builder.AppendLine();
            builder.AppendLine("        if (instance is global::SharpYaml.Serialization.IYamlOnDeserialized onDeserialized)");
            builder.AppendLine("        {");
            builder.AppendLine("            try");
            builder.AppendLine("            {");
            builder.AppendLine("                onDeserialized.OnDeserialized();");
            builder.AppendLine("            }");
            builder.AppendLine("            catch (global::System.Exception exception)");
            builder.AppendLine("            {");
            builder.Append("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowCallbackInvocationFailed(reader, typeof(").Append(typeName).AppendLine("), \"IYamlOnDeserialized.OnDeserialized\", exception);");
            builder.AppendLine("            }");
            builder.AppendLine("        }");
        }

        builder.AppendLine();
        builder.AppendLine("        reader.Read();");
        builder.AppendLine("        return instance;");
    }

    private static void EmitDefaultsConstruction(
        StringBuilder builder,
        int index,
        string typeName,
        ImmutableArray<IParameterSymbol> parameters,
        string[] parameterValueVarNames,
        MemberModel[] requiredKeywordInitMembers,
        string indent)
    {
        builder.Append(indent).Append("__defaults").Append(index).Append(" = new ").Append(typeName).Append('(');
        for (var i = 0; i < parameters.Length; i++)
        {
            if (i != 0)
            {
                builder.Append(", ");
            }

            builder.Append(parameterValueVarNames[i]);
        }

        if (requiredKeywordInitMembers.Length != 0)
        {
            builder.AppendLine(")");
            builder.Append(indent).AppendLine("{");
            for (var i = 0; i < requiredKeywordInitMembers.Length; i++)
            {
                builder.Append(indent).Append("    ").Append(requiredKeywordInitMembers[i].Symbol.Name).AppendLine(" = default!,");
            }

            builder.Append(indent).AppendLine("};");
        }
        else
        {
            builder.AppendLine(");");
        }
    }

    private static void EmitReadValue(
        StringBuilder builder,
        int index,
        ITypeSymbol typeSymbol,
        string typeName,
        ImmutableArray<DerivedTypeMappingModel> derivedTypeMappings,
        Dictionary<ITypeSymbol, int> indexByType,
        JsonNamingPolicy? propertyNamingPolicy,
        SourceGenerationOptionsModel sourceGenerationOptions)
    {
        var attributeConverterTypeName = GetYamlConverterAttributeTypeName((ISymbol)typeSymbol);
        var propertyNameComparerExpression = GetPropertyNameComparerExpression(sourceGenerationOptions);
        var mergeEnabledExpression = GetMergeEnabledExpression(sourceGenerationOptions);
        var duplicateKeyHandling = GetDuplicateKeyHandling(sourceGenerationOptions);

        var mutableDictionary = TryGetDictionaryTypes(typeSymbol, out _, out _, out var dictionaryKind)
            && dictionaryKind != DictionaryKind.IReadOnlyDictionary;
        builder.Append("    private static ").Append(typeName).Append(typeSymbol.IsReferenceType ? "?" : string.Empty).Append(" ReadValue").Append(index)
            .Append("(global::SharpYaml.Serialization.YamlReader reader, RuntimeCustomConverterCache runtimeConverters");
        if (mutableDictionary)
        {
            builder.Append(", ").Append(typeName).Append("? existingValue = null");
        }
        builder.AppendLine(")");
        builder.AppendLine("    {");
        if (attributeConverterTypeName is not null)
        {
            builder.Append("        global::SharpYaml.Serialization.YamlConverter attributeConverter = new ").Append(attributeConverterTypeName).AppendLine("();");
            builder.AppendLine("        if (attributeConverter is global::SharpYaml.Serialization.YamlConverterFactory factory)");
            builder.AppendLine("        {");
            builder.AppendLine("            var converterOptions = reader.Options;");
            builder.Append("            var created = factory.CreateConverter(typeof(").Append(typeName).AppendLine("), converterOptions);");
            builder.AppendLine("            if (created is null || !created.CanConvert(typeof(" + typeName + ")))");
            builder.AppendLine("            {");
            builder.AppendLine("                throw new global::System.InvalidOperationException(\"Converter factory returned an invalid converter.\");");
            builder.AppendLine("            }");
            builder.Append("            return (").Append(typeName).AppendLine(")created.Read(reader, typeof(" + typeName + "))!;");
            builder.AppendLine("        }");
            builder.Append("        return (").Append(typeName).AppendLine(")attributeConverter.Read(reader, typeof(" + typeName + "))!;");
            builder.AppendLine("    }");
            return;
        }

        EmitReadWithRuntimeCustomConverter(builder, typeSymbol, typeName, "        ", variableSuffix: "Root" + index.ToString(global::System.Globalization.CultureInfo.InvariantCulture), convertedValue =>
        {
            builder.Append("            return ").Append(convertedValue).AppendLine(";");
        });

        if (TryEmitReadWithStaticOptionsConverter(builder, sourceGenerationOptions, typeSymbol, "        ", convertedValue =>
        {
            builder.Append("            return ").Append(convertedValue).AppendLine(";");
        }))
        {
            builder.AppendLine("    }");
            return;
        }

        if (IsUntypedObject(typeSymbol))
        {
            EmitReadWithUntypedObjectConverter(builder, "        ", valueExpression =>
            {
                builder.Append("        return ").Append(valueExpression).AppendLine(";");
            });
            builder.AppendLine("    }");
            return;
        }

        if (IsBigInteger(typeSymbol))
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar) throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            EmitReadScalar(builder, typeSymbol, "value");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return value;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol is INamedTypeSymbol nullableType && nullableType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            var underlyingType = nullableType.TypeArguments[0];
            builder.AppendLine("        if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
            builder.AppendLine("        {");
            builder.AppendLine("            reader.Read();");
            builder.AppendLine("            return default;");
            builder.AppendLine("        }");
            builder.AppendLine();
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");

            EmitReadScalar(builder, underlyingType, "value");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return value;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol is INamedTypeSymbol enumType && enumType.TypeKind == TypeKind.Enum)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        var text = reader.ScalarValue ?? string.Empty;");
            builder.Append("        if (global::System.Enum.TryParse<").Append(typeName).AppendLine(">(text, ignoreCase: true, out var parsed))");
            builder.AppendLine("        {");
            builder.AppendLine("            reader.Read();");
            builder.AppendLine("            return parsed;");
            builder.AppendLine("        }");
            builder.AppendLine("        if (global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var numeric))");
            builder.AppendLine("        {");
            builder.AppendLine("            reader.Read();");
            builder.Append("            return (").Append(typeName).AppendLine(")global::System.Enum.ToObject(typeof(" + typeName + "), numeric);");
            builder.AppendLine("        }");
            builder.AppendLine("        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidEnumScalar(reader, text);");
            builder.AppendLine("    }");
            return;
        }

        if (TryGetArrayElementType(typeSymbol, out var arrayElementType))
        {
            var elementTypeName = arrayElementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append("        if (reader.TryReadAlias<").Append(typeName).AppendLine(">(out var rootAliasValue))");
            builder.AppendLine("        {");
            builder.AppendLine("            return rootAliasValue;");
            builder.AppendLine("        }");
            builder.AppendLine("        if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
            builder.AppendLine("        {");
            builder.AppendLine("            reader.Read();");
            builder.AppendLine("            return default;");
            builder.AppendLine("        }");
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartSequence)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedSequence(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        var rootAnchor = reader.Anchor;");
            builder.AppendLine("        reader.Read();");
            builder.Append("        var list = new global::System.Collections.Generic.List<").Append(elementTypeName).AppendLine(">();");
            builder.AppendLine("        while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
            builder.AppendLine("        {");
            EmitRecoverableItemRead(builder, sourceGenerationOptions, arrayElementType, indexByType, "element", "list.Add(element);", typeName, "null", indent: "            ");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        var array = list.ToArray();");
            builder.AppendLine("        if (rootAnchor is not null) { reader.RegisterAnchor(rootAnchor, array); }");
            builder.AppendLine("        return array;");
            builder.AppendLine("    }");
            return;
        }

        if (TryGetSequenceElementType(typeSymbol, out var sequenceElementType, out var sequenceKind))
        {
            var elementTypeName = sequenceElementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append("        if (reader.TryReadAlias<").Append(typeName).AppendLine(">(out var rootAliasValue))");
            builder.AppendLine("        {");
            builder.AppendLine("            return rootAliasValue;");
            builder.AppendLine("        }");
            builder.AppendLine("        if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
            builder.AppendLine("        {");
            builder.AppendLine("            reader.Read();");
            builder.AppendLine("            return default;");
            builder.AppendLine("        }");
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartSequence)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedSequence(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        var rootAnchor = reader.Anchor;");
            builder.AppendLine("        reader.Read();");

            switch (sequenceKind)
            {
                case SequenceKind.Set:
                    builder.Append("        var set = new global::System.Collections.Generic.HashSet<").Append(elementTypeName).AppendLine(">();");
                    builder.AppendLine("        if (rootAnchor is not null) { reader.RegisterAnchor(rootAnchor, set); }");
                    builder.AppendLine("        while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("        {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "set.Add(element);", typeName, "set", indent: "            ");
                    builder.AppendLine("        }");
                    builder.AppendLine("        reader.Read();");
                    builder.AppendLine("        return set;");
                    builder.AppendLine("    }");
                    return;

                case SequenceKind.ImmutableArray:
                    builder.Append("        var builderArray = global::System.Collections.Immutable.ImmutableArray.CreateBuilder<").Append(elementTypeName).AppendLine(">();");
                    builder.AppendLine("        while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("        {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "builderArray.Add(element);", typeName, "null", indent: "            ");
                    builder.AppendLine("        }");
                    builder.AppendLine("        reader.Read();");
                    builder.AppendLine("        var immutableArray = builderArray.ToImmutable();");
                    builder.AppendLine("        if (rootAnchor is not null) { reader.RegisterAnchor(rootAnchor, immutableArray); }");
                    builder.AppendLine("        return immutableArray;");
                    builder.AppendLine("    }");
                    return;

                case SequenceKind.ImmutableList:
                    builder.Append("        var builderList = global::System.Collections.Immutable.ImmutableList.CreateBuilder<").Append(elementTypeName).AppendLine(">();");
                    builder.AppendLine("        while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("        {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "builderList.Add(element);", typeName, "null", indent: "            ");
                    builder.AppendLine("        }");
                    builder.AppendLine("        reader.Read();");
                    builder.AppendLine("        var immutableList = builderList.ToImmutable();");
                    builder.AppendLine("        if (rootAnchor is not null) { reader.RegisterAnchor(rootAnchor, immutableList); }");
                    builder.AppendLine("        return immutableList;");
                    builder.AppendLine("    }");
                    return;

                case SequenceKind.ImmutableHashSet:
                    builder.Append("        var builderSet = global::System.Collections.Immutable.ImmutableHashSet.CreateBuilder<").Append(elementTypeName).AppendLine(">();");
                    builder.AppendLine("        while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("        {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "builderSet.Add(element);", typeName, "null", indent: "            ");
                    builder.AppendLine("        }");
                    builder.AppendLine("        reader.Read();");
                    builder.AppendLine("        var immutableSet = builderSet.ToImmutable();");
                    builder.AppendLine("        if (rootAnchor is not null) { reader.RegisterAnchor(rootAnchor, immutableSet); }");
                    builder.AppendLine("        return immutableSet;");
                    builder.AppendLine("    }");
                    return;

                case SequenceKind.MutableCollection:
                    builder.Append("        var collection = new ").Append(typeName).AppendLine("();");
                    builder.AppendLine("        if (rootAnchor is not null) { reader.RegisterAnchor(rootAnchor, collection); }");
                    builder.AppendLine("        while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("        {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "collection.Add(element);", typeName, "collection", indent: "            ");
                    builder.AppendLine("        }");
                    builder.AppendLine("        reader.Read();");
                    builder.AppendLine("        return collection;");
                    builder.AppendLine("    }");
                    return;

                default:
                    builder.Append("        var list = new global::System.Collections.Generic.List<").Append(elementTypeName).AppendLine(">();");
                    builder.AppendLine("        if (rootAnchor is not null) { reader.RegisterAnchor(rootAnchor, list); }");
                    builder.AppendLine("        while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("        {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "list.Add(element);", typeName, "list", indent: "            ");
                    builder.AppendLine("        }");
                    builder.AppendLine("        reader.Read();");
                    builder.AppendLine("        return list;");
                    builder.AppendLine("    }");
                    return;
            }
        }

        if (TryGetDictionaryTypes(typeSymbol, out var dictionaryKeyType, out var dictionaryValueType, out _))
        {
            var keyTypeName = dictionaryKeyType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var valueTypeName = dictionaryValueType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append("        if (reader.TryReadAlias<").Append(typeName).AppendLine(">(out var rootAliasValue))");
            builder.AppendLine("        {");
            builder.AppendLine("            return rootAliasValue;");
            builder.AppendLine("        }");
            builder.AppendLine("        if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
            builder.AppendLine("        {");
            builder.AppendLine("            reader.Read();");
            builder.AppendLine("            return default;");
            builder.AppendLine("        }");
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartMapping)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedMapping(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        var rootAnchor = reader.Anchor;");
            builder.AppendLine("        reader.Read();");

            var dictionaryKeyIsString = dictionaryKeyType.SpecialType == SpecialType.System_String;
            var detectsDuplicateKeys = !string.Equals(duplicateKeyHandling, "LastWins", StringComparison.Ordinal);
            if ((dictionaryKeyIsString &&
                 (propertyNameComparerExpression.Contains("options.", StringComparison.Ordinal) ||
                  mergeEnabledExpression.Contains("options.", StringComparison.Ordinal))) ||
                duplicateKeyHandling is null)
            {
                builder.AppendLine("        var options = reader.Options;");
            }

            var dictionaryTypePrefix = GetDictionaryTypePrefix(typeSymbol);

            // A Dictionary<string, TValue> this reader creates holds exactly the explicit keys read so far, until a merge
            // key adds others or a rejected value leaves a key out: until then its own keys detect duplicates, and no
            // key set is allocated for it. Most dictionaries never need one.
            var keysInDictionary = dictionaryKeyIsString && string.Equals(dictionaryTypePrefix, "global::System.Collections.Generic.Dictionary", StringComparison.Ordinal);
            if (dictionaryKeyIsString)
            {
                builder.Append("        var dictionary = ").Append(mutableDictionary ? "existingValue ?? " : string.Empty).Append("new ").Append(dictionaryTypePrefix).Append("<string, ").Append(valueTypeName)
                    .Append(">(").Append(propertyNameComparerExpression).AppendLine(");");
                builder.Append("        var mergeEnabled = ").Append(mergeEnabledExpression).AppendLine(";");
                if (keysInDictionary)
                {
                    builder.AppendLine("        global::System.Collections.Generic.ISet<string>? explicitKeys = null;");
                    builder.AppendLine("        global::System.Collections.Generic.ISet<string>? mergedKeys = null;");
                    if (detectsDuplicateKeys)
                    {
                        builder.AppendLine("        global::System.Collections.Generic.ISet<string>? seenKeys = null;");
                        builder.AppendLine("        var seenKeysUseDictionary = false;");
                    }

                    // An existing dictionary may hold entries that are not keys of this mapping.
                    builder.Append("        var keysInDictionary = ").Append(mutableDictionary ? "existingValue is null" : "true").AppendLine(";");
                    builder.AppendLine("        void TrackKeys(bool addDictionaryKeys)");
                    builder.AppendLine("        {");
                    builder.AppendLine("            keysInDictionary = false;");
                    builder.AppendLine("            explicitKeys = mergeEnabled");
                    builder.Append("                ? CreateDictionaryKeySet(dictionary) ?? new global::System.Collections.Generic.HashSet<string>(").Append(propertyNameComparerExpression).AppendLine(")");
                    builder.AppendLine("                : null;");
                    if (detectsDuplicateKeys)
                    {
                        builder.Append("            seenKeys = ");
                        if (duplicateKeyHandling is null)
                        {
                            builder.Append("options.DuplicateKeyHandling == global::SharpYaml.YamlDuplicateKeyHandling.LastWins ? null : ");
                        }

                        builder.AppendLine("CreateDictionaryKeySet(dictionary);");
                        builder.Append("            seenKeysUseDictionary = ");
                        if (duplicateKeyHandling is null)
                        {
                            builder.Append("options.DuplicateKeyHandling != global::SharpYaml.YamlDuplicateKeyHandling.LastWins && ");
                        }

                        builder.AppendLine("seenKeys is null;");
                        builder.AppendLine("            if (seenKeysUseDictionary) { seenKeys = new global::System.Collections.Generic.HashSet<string>(); }");
                    }

                    builder.AppendLine("            if (addDictionaryKeys)");
                    builder.AppendLine("            {");
                    builder.AppendLine("                foreach (var explicitKey in dictionary.Keys)");
                    builder.AppendLine("                {");
                    builder.AppendLine("                    explicitKeys?.Add(explicitKey);");
                    if (detectsDuplicateKeys)
                    {
                        builder.AppendLine("                    seenKeys?.Add(explicitKey);");
                    }

                    builder.AppendLine("                }");
                    builder.AppendLine("            }");
                    builder.AppendLine("        }");
                    builder.AppendLine("        if (!keysInDictionary) { TrackKeys(addDictionaryKeys: false); }");
                }
                else
                {
                    builder.AppendLine("        global::System.Collections.Generic.ISet<string>? explicitKeys = mergeEnabled");
                    builder.Append("            ? CreateDictionaryKeySet(dictionary) ?? new global::System.Collections.Generic.HashSet<string>(").Append(propertyNameComparerExpression).AppendLine(")");
                    builder.AppendLine("            : null;");
                    builder.AppendLine("        global::System.Collections.Generic.ISet<string>? mergedKeys = null;");
                    EmitDictionarySeenKeys(builder, duplicateKeyHandling, propertyNameComparerExpression, "seenKeys", "        ", "string", "dictionary");
                }
            }
            else
            {
                builder.Append("        var dictionary = ").Append(mutableDictionary ? "existingValue ?? " : string.Empty).Append("new ").Append(dictionaryTypePrefix).Append("<").Append(keyTypeName).Append(", ").Append(valueTypeName).AppendLine(">();");
                EmitDictionarySeenKeys(builder, duplicateKeyHandling, propertyNameComparerExpression, "seenKeys", "        ", keyTypeName, "dictionary");
            }

            builder.AppendLine("        if (rootAnchor is not null) { reader.RegisterAnchor(rootAnchor, dictionary); }");
            builder.AppendLine("        while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndMapping)");
            builder.AppendLine("        {");
            if (dictionaryKeyIsString)
            {
                builder.AppendLine("            if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
                builder.AppendLine("            {");
                builder.AppendLine("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalarKey(reader);");
                builder.AppendLine("            }");
            }

            if (dictionaryKeyType.SpecialType == SpecialType.System_String)
            {
                builder.AppendLine("            var key = reader.ScalarValue ?? string.Empty;");
                builder.AppendLine("            var keyIsPlain = reader.ScalarStyle == global::SharpYaml.ScalarStyle.Plain;");
                builder.AppendLine("            reader.Read();");
            }
            else
            {
                builder.AppendLine("            var keyStart = reader.Start;");
                builder.AppendLine("            var keyEnd = reader.End;");
                builder.Append("            var key = default(").Append(keyTypeName).AppendLine(");");
                builder.AppendLine("            try");
                builder.AppendLine("            {");
                EmitReadKnownType(builder, sourceGenerationOptions, dictionaryKeyType, indexByType, "rawKey", "                ");
                builder.AppendLine("                key = rawKey;");
                builder.AppendLine("            }");
                builder.AppendLine("            catch (global::SharpYaml.YamlException) { throw; }");
                builder.AppendLine("            catch (global::System.Exception exception)");
                builder.AppendLine("            {");
                builder.AppendLine("                throw new global::SharpYaml.YamlException(reader.SourceName, keyStart, keyEnd, exception.Message, exception);");
                builder.AppendLine("            }");
                if (dictionaryKeyType.IsReferenceType || dictionaryKeyType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T })
                {
                    builder.AppendLine("            if (key is null) { throw new global::SharpYaml.YamlException(reader.SourceName, keyStart, keyEnd, \"Dictionary key cannot be null.\"); }");
                }
            }

            if (dictionaryKeyType.SpecialType == SpecialType.System_String)
            {
                builder.AppendLine("            if (mergeEnabled && global::System.String.Equals(key, \"<<\", global::System.StringComparison.Ordinal) && keyIsPlain)");
                builder.AppendLine("            {");
                if (keysInDictionary)
                {
                    // The merge adds keys that are not explicit ones.
                    builder.AppendLine("                if (keysInDictionary) { TrackKeys(addDictionaryKeys: true); }");
                }

                builder.Append("                if (reader.Options.InvalidValueHandling != global::SharpYaml.YamlInvalidValueHandling.FailFast")
                    .Append(detectsDuplicateKeys ? " || seenKeysUseDictionary" : string.Empty).AppendLine(")");
                builder.AppendLine("                {");
                builder.Append("                    mergedKeys ??= CreateDictionaryKeySet(dictionary) ?? new global::System.Collections.Generic.HashSet<string>(").Append(propertyNameComparerExpression).AppendLine(");");
                builder.AppendLine("                }");
                builder.AppendLine("                if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
                builder.AppendLine("                {");
                builder.AppendLine("                    reader.Read();");
                builder.AppendLine("                }");
                builder.AppendLine("                else if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.StartMapping || reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Alias)");
                builder.AppendLine("                {");
                builder.Append("                    var merged = ReadValue").Append(index).AppendLine("(reader, runtimeConverters);");
                builder.AppendLine("                    if (merged is not null)");
                builder.AppendLine("                    {");
                builder.AppendLine("                        foreach (var pair in merged)");
                builder.AppendLine("                        {");
                builder.AppendLine("                            if (explicitKeys is not null && explicitKeys.Contains(pair.Key))");
                builder.AppendLine("                            {");
                builder.AppendLine("                                continue;");
                builder.AppendLine("                            }");
                builder.AppendLine("                            dictionary[pair.Key] = pair.Value;");
                builder.AppendLine("                            mergedKeys?.Add(pair.Key);");
                builder.AppendLine("                        }");
                builder.AppendLine("                    }");
                builder.AppendLine("                }");
                builder.AppendLine("                else if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.StartSequence)");
                builder.AppendLine("                {");
                builder.AppendLine("                    reader.Read();");
                builder.AppendLine("                    while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                builder.AppendLine("                    {");
                builder.AppendLine("                        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartMapping && reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Alias)");
                builder.AppendLine("                        {");
                builder.AppendLine("                            throw new global::SharpYaml.YamlException(reader.SourceName, reader.Start, reader.End, \"Merge sequence entries must be mappings.\");");
                builder.AppendLine("                        }");
                builder.Append("                        var merged = ReadValue").Append(index).AppendLine("(reader, runtimeConverters);");
                builder.AppendLine("                        if (merged is not null)");
                builder.AppendLine("                        {");
                builder.AppendLine("                            foreach (var pair in merged)");
                builder.AppendLine("                            {");
                builder.AppendLine("                                if (explicitKeys is not null && explicitKeys.Contains(pair.Key))");
                builder.AppendLine("                                {");
                builder.AppendLine("                                    continue;");
                builder.AppendLine("                                }");
                builder.AppendLine("                                dictionary[pair.Key] = pair.Value;");
                builder.AppendLine("                                mergedKeys?.Add(pair.Key);");
                builder.AppendLine("                            }");
                builder.AppendLine("                        }");
                builder.AppendLine("                    }");
                builder.AppendLine("                    reader.Read();");
                builder.AppendLine("                }");
                builder.AppendLine("                else");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw new global::SharpYaml.YamlException(reader.SourceName, reader.Start, reader.End, \"Merge key value must be a mapping or a sequence of mappings.\");");
                builder.AppendLine("                }");
                builder.AppendLine("                continue;");
                builder.AppendLine("            }");
                builder.AppendLine("            explicitKeys?.Add(key);");
                builder.AppendLine("            var wasMerged = mergedKeys?.Remove(key) == true;");
            }

            if (dictionaryKeyType.SpecialType == SpecialType.System_String)
            {
                if (detectsDuplicateKeys)
                {
                    if (keysInDictionary)
                    {
                        var detectsAtRuntime = duplicateKeyHandling is null ? "options.DuplicateKeyHandling != global::SharpYaml.YamlDuplicateKeyHandling.LastWins && " : string.Empty;
                        builder.Append("            if (keysInDictionary ? ").Append(detectsAtRuntime).AppendLine("dictionary.ContainsKey(key) : seenKeys is not null && (!seenKeys.Add(key) || (seenKeysUseDictionary && !wasMerged && dictionary.ContainsKey(key))))");
                    }
                    else
                    {
                        builder.AppendLine("            if (seenKeys is not null && (!seenKeys.Add(key) || (seenKeysUseDictionary && !wasMerged && dictionary.ContainsKey(key))))");
                    }

                    builder.AppendLine("            {");
                    EmitDuplicateKeyHandling(builder, duplicateKeyHandling, "key", indent: "                ");
                    builder.AppendLine("            }");
                }

                // A rejected value leaves its key out of the dictionary: the key sets take over, with this key.
                var recoveredStatement = keysInDictionary
                    ? "if (keysInDictionary) { TrackKeys(addDictionaryKeys: true); explicitKeys?.Add(key); " + (detectsDuplicateKeys ? "seenKeys?.Add(key); " : string.Empty) + "} if (wasMerged) { dictionary.Remove(key); }"
                    : "if (wasMerged) { dictionary.Remove(key); }";
                EmitRecoverableItemRead(builder, sourceGenerationOptions, dictionaryValueType, indexByType, "value", "dictionary[key] = value;", typeName, "dictionary", indent: "            ", recoveredStatement: recoveredStatement);
            }
            else
            {
                if (detectsDuplicateKeys)
                {
                    builder.AppendLine("            if (seenKeys is not null && (!seenKeys.Add(key) || (seenKeysUseDictionary && dictionary.ContainsKey(key))))");
                    builder.AppendLine("            {");
                    EmitDuplicateKeyHandling(builder, duplicateKeyHandling, "key.ToString() ?? string.Empty", indent: "                ");
                    builder.AppendLine("            }");
                }

                EmitRecoverableItemRead(
                    builder, sourceGenerationOptions, dictionaryValueType, indexByType, "value", "dictionary[key] = value;", typeName, "dictionary", indent: "            ");
            }
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return dictionary;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_String)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        var value = reader.ScalarValue ?? string.Empty;");
            builder.AppendLine("        if (global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
            builder.AppendLine("        {");
            builder.AppendLine("            reader.Read();");
            builder.AppendLine("            return null;");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return value;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Boolean)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseBool(reader, out var result))");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidBooleanScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return result;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Int32)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt32(reader, out var result))");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidIntegerScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return result;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Int64)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var result))");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidIntegerScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return result;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UInt32)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt32(reader, out var result))");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt32Scalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return result;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UInt64)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(reader, out var result))");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt64Scalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return result;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Byte)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(reader, out var parsed) || parsed > byte.MaxValue)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidByteScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return (byte)parsed;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_SByte)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var parsed) || parsed is < sbyte.MinValue or > sbyte.MaxValue)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidSByteScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return (sbyte)parsed;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Int16)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var parsed) || parsed is < short.MinValue or > short.MaxValue)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidInt16Scalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return (short)parsed;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UInt16)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(reader, out var parsed) || parsed > ushort.MaxValue)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt16Scalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return (ushort)parsed;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_IntPtr)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var parsed))");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidNIntScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return (nint)parsed;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UIntPtr)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(reader, out var parsed))");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidNUIntScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return (nuint)parsed;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Double)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseDouble(reader, out var result))");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidFloatScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return result;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Single)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseDouble(reader, out var parsed))");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidFloatScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return (float)parsed;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Decimal)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        if (!global::SharpYaml.Serialization.YamlScalar.TryParseDecimal(reader, out var result))");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDecimalScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return result;");
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Char)
        {
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("        }");
            builder.AppendLine("        var text = reader.ScalarValue ?? string.Empty;");
            builder.AppendLine("        if (text.Length != 1) { throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidCharScalar(reader, text); }");
            builder.AppendLine("        reader.Read();");
            builder.AppendLine("        return text[0];");
            builder.AppendLine("    }");
            return;
        }

        if (IsYamlNodeType(typeSymbol))
        {
            EmitReadWithYamlNodeConverter(builder, typeName, "        ", valueExpression =>
            {
                builder.Append("        return ").Append(valueExpression).AppendLine(";");
            });
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol is INamedTypeSymbol interfaceType
            && interfaceType.TypeKind == TypeKind.Interface
            && TryGetPolymorphismInfo(interfaceType, derivedTypeMappings, out var interfacePolymorphism)
            && interfacePolymorphism.DerivedTypes.Length != 0)
        {
            builder.Append("        if (reader.TryReadAlias<").Append(typeName).AppendLine(">(out var rootAliasValue))");
            builder.AppendLine("        {");
            builder.AppendLine("            return rootAliasValue;");
            builder.AppendLine("        }");
            builder.AppendLine("        if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
            builder.AppendLine("        {");
            builder.AppendLine("            reader.Read();");
            builder.AppendLine("            return default;");
            builder.AppendLine("        }");
            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartMapping)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedMapping(reader);");
            builder.AppendLine("        }");

            EmitReadPolymorphicDispatch(
                builder,
                index,
                typeName,
                interfacePolymorphism,
                indexByType,
                sourceGenerationOptions,
                canReadBaseObject: false);
            builder.AppendLine("    }");
            return;
        }

        if (typeSymbol is INamedTypeSymbol named && (named.TypeKind == TypeKind.Class || named.TypeKind == TypeKind.Struct))
        {
            if (named.TypeKind == TypeKind.Class)
            {
                builder.Append("        if (reader.TryReadAlias<").Append(typeName).AppendLine(">(out var rootAliasValue))");
                builder.AppendLine("        {");
                builder.AppendLine("            return rootAliasValue;");
                builder.AppendLine("        }");
                builder.AppendLine("        if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
                builder.AppendLine("        {");
                builder.AppendLine("            reader.Read();");
                builder.AppendLine("            return default;");
                builder.AppendLine("        }");
            }

            builder.AppendLine("        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartMapping)");
            builder.AppendLine("        {");
            builder.AppendLine("            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedMapping(reader);");
            builder.AppendLine("        }");

            var extensionData = TryCreateExtensionDataMemberModel(named);
            var members = GetSerializableMembers(named)
                .Where(m => extensionData is null || !SymbolEqualityComparer.Default.Equals(m, extensionData.Symbol))
                .Select(m => CreateMemberModel(m, propertyNamingPolicy))
                .ToImmutableArray();

            if (named.TypeKind == TypeKind.Class && TryGetPolymorphismInfo(named, derivedTypeMappings, out var polymorphism) && polymorphism.DerivedTypes.Length != 0)
            {
                builder.AppendLine("        var rootTag = reader.Tag;");

                var discriminatorPropertyNameExpression = GetDiscriminatorPropertyNameExpression(polymorphism, sourceGenerationOptions);
                var discriminatorStyleOverride = polymorphism.DiscriminatorStyleOverrideValue ?? GetDiscriminatorStyle(sourceGenerationOptions);
                var hasDiscriminatorStyleOverride = discriminatorStyleOverride.HasValue;
                var readPropertyDiscriminatorForOverride = discriminatorStyleOverride is int readPropertyStyle && DiscriminatorStyleReadsProperty(readPropertyStyle);
                var readTagDiscriminatorForOverride = discriminatorStyleOverride is int readTagStyle && DiscriminatorStyleReadsTag(readTagStyle);

                if (!hasDiscriminatorStyleOverride || discriminatorPropertyNameExpression.Contains("options.", StringComparison.Ordinal))
                {
                    builder.AppendLine("        var options = reader.Options;");
                }

                builder.Append("        var discriminatorPropertyName = ").Append(discriminatorPropertyNameExpression).AppendLine(";");
                if (!hasDiscriminatorStyleOverride)
                {
                    builder.AppendLine("        var discriminatorStyle = options.PolymorphismOptions.DiscriminatorStyle;");
                }

                var unknownDerivedTypeHandling = polymorphism.UnknownDerivedTypeHandlingOverrideValue ?? GetUnknownDerivedTypeHandling(sourceGenerationOptions);
                if (!unknownDerivedTypeHandling.HasValue)
                {
                    builder.AppendLine("        var unknownDerivedTypeHandling = options.PolymorphismOptions.UnknownDerivedTypeHandling;");
                }
                builder.AppendLine("        var bufferedReader = reader.BufferCurrentNodeAndFindDiscriminator(discriminatorPropertyName, out var discriminatorValue);");
                builder.AppendLine("        if (!bufferedReader.Read()) { return default; }");

                if (!hasDiscriminatorStyleOverride || readPropertyDiscriminatorForOverride)
                {
                    builder.AppendLine(hasDiscriminatorStyleOverride
                        ? "        if (discriminatorValue is not null)"
                        : "        if (discriminatorStyle is not global::SharpYaml.YamlTypeDiscriminatorStyle.Tag && discriminatorValue is not null)");
                    builder.AppendLine("        {");
                    for (var i = 0; i < polymorphism.DerivedTypes.Length; i++)
                    {
                        var derived = polymorphism.DerivedTypes[i];
                        if (derived.Discriminator is null)
                        {
                            continue;
                        }

                        if (!indexByType.TryGetValue(derived.DerivedType, out var derivedIndex))
                        {
                            continue;
                        }

                        builder.Append("            if (global::System.String.Equals(discriminatorValue, ").Append(ToLiteral(derived.Discriminator))
                            .AppendLine(", global::System.StringComparison.Ordinal))");
                        builder.AppendLine("            {");
                        builder.Append("                return (").Append(typeName).Append(")ReadValue").Append(derivedIndex).AppendLine("(bufferedReader, runtimeConverters)!;");
                        builder.AppendLine("            }");
                    }

                    // When discriminator value is present but unrecognized, try default type before failing
                    if (polymorphism.DefaultDerivedType is not null && indexByType.TryGetValue(polymorphism.DefaultDerivedType, out var defaultIndexForUnknown))
                    {
                        builder.Append("            return (").Append(typeName).Append(")ReadValue").Append(defaultIndexForUnknown).AppendLine("(bufferedReader, runtimeConverters)!;");
                    }
                    else
                    {
                        EmitUnknownDerivedTypeFailure(
                            builder,
                            unknownDerivedTypeHandling,
                            "global::SharpYaml.Serialization.YamlThrowHelper.ThrowUnknownTypeDiscriminator(bufferedReader, discriminatorValue, typeof(" + typeName + "))",
                            indent: "            ");
                    }
                    builder.AppendLine("        }");
                }

                if (!hasDiscriminatorStyleOverride || readTagDiscriminatorForOverride)
                {
                    builder.AppendLine(hasDiscriminatorStyleOverride
                        ? "        if (rootTag is not null)"
                        : "        if (discriminatorStyle is not global::SharpYaml.YamlTypeDiscriminatorStyle.Property && rootTag is not null)");
                    builder.AppendLine("        {");
                    for (var i = 0; i < polymorphism.DerivedTypes.Length; i++)
                    {
                        var derived = polymorphism.DerivedTypes[i];
                        if (derived.Tag is null)
                        {
                            continue;
                        }

                        if (!indexByType.TryGetValue(derived.DerivedType, out var derivedIndex))
                        {
                            continue;
                        }

                        builder.Append("            if (global::System.String.Equals(rootTag, ").Append(ToLiteral(derived.Tag))
                            .AppendLine(", global::System.StringComparison.Ordinal))");
                        builder.AppendLine("            {");
                        builder.Append("                return (").Append(typeName).Append(")ReadValue").Append(derivedIndex).AppendLine("(bufferedReader, runtimeConverters)!;");
                        builder.AppendLine("            }");
                    }

                    // When tag is present but unrecognized, try default type before failing
                    if (polymorphism.DefaultDerivedType is not null && indexByType.TryGetValue(polymorphism.DefaultDerivedType, out var defaultIndexForUnknownTag))
                    {
                        builder.Append("            return (").Append(typeName).Append(")ReadValue").Append(defaultIndexForUnknownTag).AppendLine("(bufferedReader, runtimeConverters)!;");
                    }
                    else
                    {
                        EmitUnknownDerivedTypeFailure(
                            builder,
                            unknownDerivedTypeHandling,
                            "global::SharpYaml.Serialization.YamlThrowHelper.ThrowUnknownTypeTag(bufferedReader, rootTag, typeof(" + typeName + "))",
                            indent: "            ");
                    }
                    builder.AppendLine("        }");
                }

                // Fallback: use default derived type if available
                if (polymorphism.DefaultDerivedType is not null && indexByType.TryGetValue(polymorphism.DefaultDerivedType, out var defaultIndex))
                {
                    builder.Append("        return (").Append(typeName).Append(")ReadValue").Append(defaultIndex).AppendLine("(bufferedReader, runtimeConverters)!;");
                }
                else if (named.IsAbstract)
                {
                    builder.Append("        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowAbstractTypeWithoutDiscriminator(bufferedReader, typeof(").Append(typeName).AppendLine("));");
                }
                else
                {
                    builder.Append("        return ReadObjectCore").Append(index).AppendLine("(bufferedReader, runtimeConverters);");
                }
                builder.AppendLine("    }");
                builder.AppendLine();
                EmitReadObjectCoreMethod(builder, index, typeSymbol, typeName, members, extensionData, indexByType, propertyNamingPolicy, sourceGenerationOptions);
                return;
            }

            builder.Append("        return ReadObjectCore").Append(index).AppendLine("(reader, runtimeConverters);");
            builder.AppendLine("    }");
            builder.AppendLine();
            EmitReadObjectCoreMethod(builder, index, typeSymbol, typeName, members, extensionData, indexByType, propertyNamingPolicy, sourceGenerationOptions);
            return;
        }

        builder.AppendLine("        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowNotSupported(reader, \"The generated YAML serializer does not support this type.\");");
        builder.AppendLine("    }");
    }

    private static void EmitReadPolymorphicDispatch(
        StringBuilder builder,
        int index,
        string typeName,
        PolymorphismInfoModel polymorphism,
        Dictionary<ITypeSymbol, int> indexByType,
        SourceGenerationOptionsModel sourceGenerationOptions,
        bool canReadBaseObject)
    {
        builder.AppendLine("        var rootTag = reader.Tag;");

        var discriminatorPropertyNameExpression = GetDiscriminatorPropertyNameExpression(polymorphism, sourceGenerationOptions);
        var discriminatorStyleOverride = polymorphism.DiscriminatorStyleOverrideValue ?? GetDiscriminatorStyle(sourceGenerationOptions);
        var hasDiscriminatorStyleOverride = discriminatorStyleOverride.HasValue;
        var readPropertyDiscriminatorForOverride = discriminatorStyleOverride is int readPropertyStyle && DiscriminatorStyleReadsProperty(readPropertyStyle);
        var readTagDiscriminatorForOverride = discriminatorStyleOverride is int readTagStyle && DiscriminatorStyleReadsTag(readTagStyle);

        if (!hasDiscriminatorStyleOverride || discriminatorPropertyNameExpression.Contains("options.", StringComparison.Ordinal))
        {
            builder.AppendLine("        var options = reader.Options;");
        }

        builder.Append("        var discriminatorPropertyName = ").Append(discriminatorPropertyNameExpression).AppendLine(";");
        if (!hasDiscriminatorStyleOverride)
        {
            builder.AppendLine("        var discriminatorStyle = options.PolymorphismOptions.DiscriminatorStyle;");
        }

        var unknownDerivedTypeHandling = polymorphism.UnknownDerivedTypeHandlingOverrideValue ?? GetUnknownDerivedTypeHandling(sourceGenerationOptions);
        if (!unknownDerivedTypeHandling.HasValue)
        {
            builder.AppendLine("        var unknownDerivedTypeHandling = options.PolymorphismOptions.UnknownDerivedTypeHandling;");
        }

        builder.AppendLine("        var bufferedReader = reader.BufferCurrentNodeAndFindDiscriminator(discriminatorPropertyName, out var discriminatorValue);");
        builder.AppendLine("        if (!bufferedReader.Read()) { return default; }");

        if (!hasDiscriminatorStyleOverride || readPropertyDiscriminatorForOverride)
        {
            builder.AppendLine(hasDiscriminatorStyleOverride
                ? "        if (discriminatorValue is not null)"
                : "        if (discriminatorStyle is not global::SharpYaml.YamlTypeDiscriminatorStyle.Tag && discriminatorValue is not null)");
            builder.AppendLine("        {");
            for (var i = 0; i < polymorphism.DerivedTypes.Length; i++)
            {
                var derived = polymorphism.DerivedTypes[i];
                if (derived.Discriminator is null)
                {
                    continue;
                }

                if (!indexByType.TryGetValue(derived.DerivedType, out var derivedIndex))
                {
                    continue;
                }

                builder.Append("            if (global::System.String.Equals(discriminatorValue, ").Append(ToLiteral(derived.Discriminator))
                    .AppendLine(", global::System.StringComparison.Ordinal))");
                builder.AppendLine("            {");
                builder.Append("                return (").Append(typeName).Append(")ReadValue").Append(derivedIndex).AppendLine("(bufferedReader, runtimeConverters)!;");
                builder.AppendLine("            }");
            }

            if (polymorphism.DefaultDerivedType is not null && indexByType.TryGetValue(polymorphism.DefaultDerivedType, out var defaultIndexForUnknown))
            {
                builder.Append("            return (").Append(typeName).Append(")ReadValue").Append(defaultIndexForUnknown).AppendLine("(bufferedReader, runtimeConverters)!;");
            }
            else
            {
                EmitUnknownDerivedTypeFailure(
                    builder,
                    unknownDerivedTypeHandling,
                    "global::SharpYaml.Serialization.YamlThrowHelper.ThrowUnknownTypeDiscriminator(bufferedReader, discriminatorValue, typeof(" + typeName + "))",
                    indent: "            ");
            }

            builder.AppendLine("        }");
        }

        if (!hasDiscriminatorStyleOverride || readTagDiscriminatorForOverride)
        {
            builder.AppendLine(hasDiscriminatorStyleOverride
                ? "        if (rootTag is not null)"
                : "        if (discriminatorStyle is not global::SharpYaml.YamlTypeDiscriminatorStyle.Property && rootTag is not null)");
            builder.AppendLine("        {");
            for (var i = 0; i < polymorphism.DerivedTypes.Length; i++)
            {
                var derived = polymorphism.DerivedTypes[i];
                if (derived.Tag is null)
                {
                    continue;
                }

                if (!indexByType.TryGetValue(derived.DerivedType, out var derivedIndex))
                {
                    continue;
                }

                builder.Append("            if (global::System.String.Equals(rootTag, ").Append(ToLiteral(derived.Tag))
                    .AppendLine(", global::System.StringComparison.Ordinal))");
                builder.AppendLine("            {");
                builder.Append("                return (").Append(typeName).Append(")ReadValue").Append(derivedIndex).AppendLine("(bufferedReader, runtimeConverters)!;");
                builder.AppendLine("            }");
            }

            if (polymorphism.DefaultDerivedType is not null && indexByType.TryGetValue(polymorphism.DefaultDerivedType, out var defaultIndexForUnknownTag))
            {
                builder.Append("            return (").Append(typeName).Append(")ReadValue").Append(defaultIndexForUnknownTag).AppendLine("(bufferedReader, runtimeConverters)!;");
            }
            else
            {
                EmitUnknownDerivedTypeFailure(
                    builder,
                    unknownDerivedTypeHandling,
                    "global::SharpYaml.Serialization.YamlThrowHelper.ThrowUnknownTypeTag(bufferedReader, rootTag, typeof(" + typeName + "))",
                    indent: "            ");
            }

            builder.AppendLine("        }");
        }

        if (polymorphism.DefaultDerivedType is not null && indexByType.TryGetValue(polymorphism.DefaultDerivedType, out var defaultIndex))
        {
            builder.Append("        return (").Append(typeName).Append(")ReadValue").Append(defaultIndex).AppendLine("(bufferedReader, runtimeConverters)!;");
        }
        else if (!canReadBaseObject)
        {
            builder.Append("        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowAbstractTypeWithoutDiscriminator(bufferedReader, typeof(").Append(typeName).AppendLine("));");
        }
        else
        {
            builder.Append("        return ReadObjectCore").Append(index).AppendLine("(bufferedReader, runtimeConverters);");
        }
    }

    private static void EmitWriteMemberValue(StringBuilder builder, MemberModel member, Dictionary<ITypeSymbol, int> indexByType, string valueExpression, string indent, SourceGenerationOptionsModel sourceGenerationOptions)
    {
        var innerIndent = indent + "    ";

        if (member.Type is INamedTypeSymbol nullableType && nullableType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            var underlyingType = nullableType.TypeArguments[0];
            builder.Append(indent).Append("if (!").Append(valueExpression).AppendLine(".HasValue)");
            builder.Append(indent).AppendLine("{");
            builder.Append(innerIndent).AppendLine("writer.WriteNullValue();");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).AppendLine("else");
            builder.Append(indent).AppendLine("{");
            builder.Append(innerIndent).Append("var underlying = ").Append(valueExpression).AppendLine(".Value;");

            if (!TryEmitWriteScalar(builder, underlyingType, "underlying", indent: innerIndent))
            {
                builder.Append(innerIndent).AppendLine("throw new global::System.NotSupportedException(\"The generated YAML serializer does not support this nullable member type.\");");
            }

            builder.Append(indent).AppendLine("}");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_String)
        {
            builder.Append(indent).Append("writer.WriteString(").Append(valueExpression).AppendLine(");");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Boolean)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return;
        }

        if (member.Type.SpecialType is SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_Decimal)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_IntPtr)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_UIntPtr)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Double)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Single)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Char)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return;
        }

        if (member.Type is INamedTypeSymbol enumType && enumType.TypeKind == TypeKind.Enum)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(".ToString());");
            return;
        }

        if (TryEmitWriteScalar(builder, member.Type, valueExpression, indent))
        {
            return;
        }

        if (IsYamlNodeType(member.Type))
        {
            EmitWriteWithYamlNodeConverter(builder, member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), valueExpression, indent);
            return;
        }

        if (IsUntypedObject(member.Type))
        {
            EmitWriteWithUntypedObjectConverter(builder, valueExpression, indent);
            return;
        }

        if (TryGetArrayElementType(member.Type, out var arrayElementType))
        {
            builder.Append(indent).Append("if (").Append(valueExpression).AppendLine(" is null)");
            builder.Append(indent).AppendLine("{");
            builder.Append(innerIndent).AppendLine("writer.WriteNullValue();");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).AppendLine("else");
            builder.Append(indent).AppendLine("{");
            builder.Append(innerIndent).Append("if (writer.TryWriteReference(").Append(valueExpression).AppendLine("))");
            builder.Append(innerIndent).AppendLine("{");
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(innerIndent).AppendLine("else");
            builder.Append(innerIndent).AppendLine("{");
            builder.Append(innerIndent + "    ").AppendLine("writer.WriteStartSequence();");
            builder.Append(innerIndent + "    ").Append("for (var i = 0; i < ").Append(valueExpression).AppendLine(".Length; i++)");
            builder.Append(innerIndent + "    ").AppendLine("{");
            builder.Append(innerIndent + "        ").Append("var element = ").Append(valueExpression).AppendLine("[i];");
            EmitWriteKnownType(builder, sourceGenerationOptions, arrayElementType, indexByType, "element", indent: innerIndent + "        ");
            builder.Append(innerIndent + "    ").AppendLine("}");
            builder.Append(innerIndent + "    ").AppendLine("writer.WriteEndSequence();");
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        if (TryGetSequenceElementType(member.Type, out var sequenceElementType, out var sequenceKind))
        {
            if (sequenceKind == SequenceKind.ImmutableArray)
            {
                builder.Append(indent).Append("if (").Append(valueExpression).AppendLine(".IsDefault)");
                builder.Append(indent).AppendLine("{");
                builder.Append(innerIndent).AppendLine("writer.WriteNullValue();");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).AppendLine("else");
                builder.Append(indent).AppendLine("{");
                builder.Append(innerIndent).AppendLine("writer.WriteStartSequence();");
                builder.Append(innerIndent).Append("for (var i = 0; i < ").Append(valueExpression).AppendLine(".Length; i++)");
                builder.Append(innerIndent).AppendLine("{");
                builder.Append(innerIndent + "    ").Append("var element = ").Append(valueExpression).AppendLine("[i];");
                EmitWriteKnownType(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", indent: innerIndent + "    ");
                builder.Append(innerIndent).AppendLine("}");
                builder.Append(innerIndent).AppendLine("writer.WriteEndSequence();");
                builder.Append(indent).AppendLine("}");
                return;
            }

            builder.Append(indent).Append("if (").Append(valueExpression).AppendLine(" is null)");
            builder.Append(indent).AppendLine("{");
            builder.Append(innerIndent).AppendLine("writer.WriteNullValue();");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).AppendLine("else");
            builder.Append(indent).AppendLine("{");
            builder.Append(innerIndent).Append("if (writer.TryWriteReference(").Append(valueExpression).AppendLine("))");
            builder.Append(innerIndent).AppendLine("{");
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(innerIndent).AppendLine("else");
            builder.Append(innerIndent).AppendLine("{");
            builder.Append(innerIndent + "    ").AppendLine("writer.WriteStartSequence();");
            if (sequenceKind == SequenceKind.List)
            {
                builder.Append(innerIndent + "    ").Append("for (var i = 0; i < ").Append(valueExpression).AppendLine(".Count; i++)");
                builder.Append(innerIndent + "    ").AppendLine("{");
                builder.Append(innerIndent + "        ").Append("var element = ").Append(valueExpression).AppendLine("[i];");
                EmitWriteKnownType(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", indent: innerIndent + "        ");
                builder.Append(innerIndent + "    ").AppendLine("}");
            }
            else
            {
                builder.Append(innerIndent + "    ").Append("foreach (var element in ").Append(valueExpression).AppendLine(")");
                builder.Append(innerIndent + "    ").AppendLine("{");
                EmitWriteKnownType(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", indent: innerIndent + "        ");
                builder.Append(innerIndent + "    ").AppendLine("}");
            }
            builder.Append(innerIndent + "    ").AppendLine("writer.WriteEndSequence();");
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        if (TryGetDictionaryTypes(member.Type, out var dictionaryKeyType, out var dictionaryValueType, out _))
        {
            builder.Append(indent).Append("if (").Append(valueExpression).AppendLine(" is null)");
            builder.Append(indent).AppendLine("{");
            builder.Append(innerIndent).AppendLine("writer.WriteNullValue();");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).AppendLine("else");
            builder.Append(indent).AppendLine("{");
            builder.Append(innerIndent).Append("if (writer.TryWriteReference(").Append(valueExpression).AppendLine("))");
            builder.Append(innerIndent).AppendLine("{");
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(innerIndent).AppendLine("else");
            builder.Append(innerIndent).AppendLine("{");
            builder.Append(innerIndent + "    ").AppendLine("writer.WriteStartMapping();");
            builder.Append(innerIndent + "    ").Append("foreach (var pair in ").Append(valueExpression).AppendLine(")");
            builder.Append(innerIndent + "    ").AppendLine("{");

            if (dictionaryKeyType.SpecialType == SpecialType.System_String)
            {
                builder.Append(innerIndent + "        ").AppendLine("var key = writer.ConvertDictionaryKey(pair.Key);");
                builder.Append(innerIndent + "        ").AppendLine("writer.WritePropertyName(key);");
            }
            else if (dictionaryKeyType is INamedTypeSymbol enumType2 && enumType2.TypeKind == TypeKind.Enum)
            {
                builder.Append(innerIndent + "        ").AppendLine("writer.WritePropertyName(pair.Key.ToString());");
            }
            else if (dictionaryKeyType.SpecialType == SpecialType.System_Boolean)
            {
                builder.Append(innerIndent + "        ").AppendLine("writer.WritePropertyName(pair.Key ? \"true\" : \"false\");");
            }
            else if (dictionaryKeyType.SpecialType == SpecialType.System_Double)
            {
                builder.Append(innerIndent + "        ").AppendLine("var keyText = double.IsPositiveInfinity(pair.Key) ? \".inf\" : double.IsNegativeInfinity(pair.Key) ? \"-.inf\" : double.IsNaN(pair.Key) ? \".nan\" : pair.Key.ToString(\"R\", global::System.Globalization.CultureInfo.InvariantCulture);");
                builder.Append(innerIndent + "        ").AppendLine("writer.WritePropertyName(keyText);");
            }
            else if (dictionaryKeyType.SpecialType == SpecialType.System_Single)
            {
                builder.Append(innerIndent + "        ").AppendLine("var keyText = float.IsPositiveInfinity(pair.Key) ? \".inf\" : float.IsNegativeInfinity(pair.Key) ? \"-.inf\" : float.IsNaN(pair.Key) ? \".nan\" : pair.Key.ToString(\"R\", global::System.Globalization.CultureInfo.InvariantCulture);");
                builder.Append(innerIndent + "        ").AppendLine("writer.WritePropertyName(keyText);");
            }
            else if (dictionaryKeyType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.DateTime")
            {
                builder.Append(innerIndent + "        ").AppendLine("writer.WritePropertyName(pair.Key.ToString(\"O\", global::System.Globalization.CultureInfo.InvariantCulture));");
            }
            else if (dictionaryKeyType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.DateTimeOffset")
            {
                builder.Append(innerIndent + "        ").AppendLine("writer.WritePropertyName(pair.Key.ToString(\"O\", global::System.Globalization.CultureInfo.InvariantCulture));");
            }
            else if (dictionaryKeyType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.Guid")
            {
                builder.Append(innerIndent + "        ").AppendLine("writer.WritePropertyName(pair.Key.ToString(\"D\"));");
            }
            else if (dictionaryKeyType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.TimeSpan")
            {
                builder.Append(innerIndent + "        ").AppendLine("writer.WritePropertyName(pair.Key.ToString(\"c\", global::System.Globalization.CultureInfo.InvariantCulture));");
            }
            else if (!IsKnownScalar(dictionaryKeyType))
            {
                builder.Append(innerIndent + "        ").AppendLine("writer.WriteStartMappingKey();");
                EmitWriteKnownType(builder, sourceGenerationOptions, dictionaryKeyType, indexByType, "pair.Key", indent: innerIndent + "        ");
                builder.Append(innerIndent + "        ").AppendLine("writer.WriteEndMappingKey();");
            }
            else
            {
                builder.Append(innerIndent + "        ").AppendLine("writer.WritePropertyName(((global::System.IFormattable)pair.Key).ToString(null, global::System.Globalization.CultureInfo.InvariantCulture));");
            }

            EmitWriteKnownType(builder, sourceGenerationOptions, dictionaryValueType, indexByType, "pair.Value", indent: innerIndent + "        ");
            builder.Append(innerIndent + "    ").AppendLine("}");
            builder.Append(innerIndent + "    ").AppendLine("writer.WriteEndMapping();");
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        if (indexByType.TryGetValue(member.Type, out var typeIndex))
        {
            builder.Append(indent).Append("WriteValue").Append(typeIndex).Append("(writer, ").Append(valueExpression).AppendLine(", runtimeConverters);");
            return;
        }

        builder.Append(indent).AppendLine("throw new global::System.NotSupportedException(\"The generated YAML serializer does not support this member type.\");");
    }

    private static void EmitWriteMemberValueWithCustomConverter(StringBuilder builder, MemberModel member, Dictionary<ITypeSymbol, int> indexByType, string valueExpression, string indent, SourceGenerationOptionsModel sourceGenerationOptions)
    {
        if (member.BlockSequenceMappingStyle is not null || member.BlockSequenceSequenceStyle is not null)
        {
            var mappingStyle = member.BlockSequenceMappingStyle is null
                ? "global::SharpYaml.YamlSequenceItemStyle.Default"
                : "global::SharpYaml.YamlSequenceItemStyle." + member.BlockSequenceMappingStyle;
            var sequenceStyle = member.BlockSequenceSequenceStyle is null
                ? "global::SharpYaml.YamlSequenceItemStyle.Default"
                : "global::SharpYaml.YamlSequenceItemStyle." + member.BlockSequenceSequenceStyle;

            builder.Append(indent).AppendLine("{");
            builder.Append(indent).Append("    using var blockSequenceItemStyleScope = writer.PushBlockSequenceItemStyle(")
                .Append(mappingStyle)
                .Append(", ")
                .Append(sequenceStyle)
                .AppendLine(");");
            EmitWriteMemberValueWithCustomConverterCore(builder, member, indexByType, valueExpression, indent + "    ", sourceGenerationOptions);
            builder.Append(indent).AppendLine("}");
            return;
        }

        EmitWriteMemberValueWithCustomConverterCore(builder, member, indexByType, valueExpression, indent, sourceGenerationOptions);
    }

    private static void EmitWriteMemberValueWithCustomConverterCore(StringBuilder builder, MemberModel member, Dictionary<ITypeSymbol, int> indexByType, string valueExpression, string indent, SourceGenerationOptionsModel sourceGenerationOptions)
    {
        var memberTypeName = member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (member.AttributeConverterTypeName is not null)
        {
            builder.Append(indent).Append("{").AppendLine();
            builder.Append(indent).Append("    var attributeConverter = (global::SharpYaml.Serialization.YamlConverter)new ")
                .Append(member.AttributeConverterTypeName).AppendLine("();");
            builder.Append(indent).AppendLine("    if (attributeConverter is global::SharpYaml.Serialization.YamlConverterFactory factory)");
            builder.Append(indent).AppendLine("    {");
            builder.Append(indent).AppendLine("        var converterOptions = writer.Options;");
            builder.Append(indent).Append("        attributeConverter = factory.CreateConverter(typeof(").Append(memberTypeName).AppendLine("), converterOptions);");
            builder.Append(indent).AppendLine("        if (attributeConverter is null || !attributeConverter.CanConvert(typeof(" + memberTypeName + ")))");
            builder.Append(indent).AppendLine("        {");
            builder.Append(indent).AppendLine("            throw new global::System.InvalidOperationException(\"Attribute converter factory returned an invalid converter.\");");
            builder.Append(indent).AppendLine("        }");
            builder.Append(indent).AppendLine("    }");
            builder.Append(indent).Append("    attributeConverter.Write(writer, ").Append(valueExpression).AppendLine(");");
            builder.Append(indent).AppendLine("}");
            return;
        }

        var runtimeSuffix = GetStableIdentifierSuffix(member.Symbol.Name + ":" + memberTypeName);
        var runtimeConverterName = "runtimeConverter" + runtimeSuffix;
        builder.Append(indent).AppendLine("{");
        EmitRuntimeConverterWrite(builder, member.Type, memberTypeName, valueExpression, runtimeConverterName, indent, emitReturn: false);
        builder.Append(indent).AppendLine("else");
        builder.Append(indent).AppendLine("{");
        var innerIndent = indent + "    ";
        if (TryEmitWriteWithStaticOptionsConverter(builder, sourceGenerationOptions, member.Type, valueExpression, innerIndent, emitReturn: false))
        {
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        EmitWriteMemberValue(builder, member, indexByType, valueExpression, innerIndent, sourceGenerationOptions);
        builder.Append(indent).AppendLine("}");
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitReadMemberValue(StringBuilder builder, MemberModel member, Dictionary<ITypeSymbol, int> indexByType, SourceGenerationOptionsModel sourceGenerationOptions)
    {
        var propertyNameComparerExpression = GetPropertyNameComparerExpression(sourceGenerationOptions);
        var mergeEnabledExpression = GetMergeEnabledExpression(sourceGenerationOptions);
        var duplicateKeyHandling = GetDuplicateKeyHandling(sourceGenerationOptions);

        if (IsBigInteger(member.Type))
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar) throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            EmitReadScalar(builder, member.Type, "bigIntegerValue", indent: "                ");
            builder.Append("                ").Append(member.AssignExpression("bigIntegerValue")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type is INamedTypeSymbol nullableType && nullableType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            var underlyingType = nullableType.TypeArguments[0];
            builder.AppendLine("                if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
            builder.AppendLine("                {");
            builder.Append("                    ").Append(member.AssignExpression("default")).AppendLine(";");
            builder.AppendLine("                    reader.Read();");
            builder.AppendLine("                }");
            builder.AppendLine("                else");
            builder.AppendLine("                {");
            builder.AppendLine("                    if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                    {");
            builder.AppendLine("                        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                    }");
            builder.AppendLine("                    var text = reader.ScalarValue ?? string.Empty;");
            EmitReadScalar(builder, underlyingType, "value", textExpression: "text", indent: "                    ");
            builder.Append("                    ").Append(member.AssignExpression("value")).AppendLine(";");
            builder.AppendLine("                    reader.Read();");
            builder.AppendLine("                }");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_String)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
            builder.AppendLine("                {");
            builder.Append("                    ").Append(member.AssignExpression("default")).AppendLine(";");
            builder.AppendLine("                    reader.Read();");
            builder.AppendLine("                }");
            builder.AppendLine("                else");
            builder.AppendLine("                {");
            builder.Append("                    ").Append(member.AssignExpression("reader.ScalarValue ?? string.Empty")).AppendLine(";");
            builder.AppendLine("                    reader.Read();");
            builder.AppendLine("                }");
            return;
        }

        if (IsUntypedObject(member.Type))
        {
            EmitReadWithUntypedObjectConverter(builder, "                ", valueExpression =>
            {
                builder.Append("                ").Append(member.AssignExpression(valueExpression)).AppendLine(";");
            });
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Boolean)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseBool(reader, out var parsedBool))");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidBooleanScalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("parsedBool")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Byte)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(reader, out var parsedByte) || parsedByte > byte.MaxValue)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidByteScalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("(byte)parsedByte")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_SByte)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var parsedSByte) || parsedSByte is < sbyte.MinValue or > sbyte.MaxValue)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidSByteScalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("(sbyte)parsedSByte")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Int16)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var parsedInt16) || parsedInt16 is < short.MinValue or > short.MaxValue)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidInt16Scalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("(short)parsedInt16")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_UInt16)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(reader, out var parsedUInt16) || parsedUInt16 > ushort.MaxValue)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt16Scalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("(ushort)parsedUInt16")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Int32)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt32(reader, out var parsed))");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidIntegerScalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("parsed")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Int64)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var parsedInt64))");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidIntegerScalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("parsedInt64")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_UInt32)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt32(reader, out var parsedUInt32))");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt32Scalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("parsedUInt32")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_UInt64)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(reader, out var parsedUInt64))");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt64Scalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("parsedUInt64")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_IntPtr)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var parsedIntPtr))");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidNIntScalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("(nint)parsedIntPtr")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_UIntPtr)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(reader, out var parsedUIntPtr))");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidNUIntScalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("(nuint)parsedUIntPtr")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Double)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseDouble(reader, out var parsedDouble))");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidFloatScalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("parsedDouble")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Single)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseDouble(reader, out var parsedSingle))");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidFloatScalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("(float)parsedSingle")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Decimal)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                if (!global::SharpYaml.Serialization.YamlScalar.TryParseDecimal(reader, out var parsedDecimal))");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDecimalScalar(reader);");
            builder.AppendLine("                }");
            builder.Append("                ").Append(member.AssignExpression("parsedDecimal")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type.SpecialType == SpecialType.System_Char)
        {
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                var text = reader.ScalarValue ?? string.Empty;");
            builder.AppendLine("                if (text.Length != 1) { throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidCharScalar(reader, text); }");
            builder.Append("                ").Append(member.AssignExpression("text[0]")).AppendLine(";");
            builder.AppendLine("                reader.Read();");
            return;
        }

        if (member.Type is INamedTypeSymbol systemType &&
            string.Equals(systemType.ContainingNamespace?.ToDisplayString(), "System", StringComparison.Ordinal))
        {
            if (string.Equals(systemType.Name, "DateTime", StringComparison.Ordinal))
            {
                builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
                builder.AppendLine("                }");
                builder.AppendLine("                if (!global::System.DateTime.TryParse(reader.ScalarValue, global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.RoundtripKind, out var parsedDateTime))");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDateTimeScalar(reader);");
                builder.AppendLine("                }");
                builder.Append("                ").Append(member.AssignExpression("parsedDateTime")).AppendLine(";");
                builder.AppendLine("                reader.Read();");
                return;
            }

            if (string.Equals(systemType.Name, "DateTimeOffset", StringComparison.Ordinal))
            {
                builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
                builder.AppendLine("                }");
                builder.AppendLine("                if (!global::System.DateTimeOffset.TryParse(reader.ScalarValue, global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.RoundtripKind, out var parsedDateTimeOffset))");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDateTimeOffsetScalar(reader);");
                builder.AppendLine("                }");
                builder.Append("                ").Append(member.AssignExpression("parsedDateTimeOffset")).AppendLine(";");
                builder.AppendLine("                reader.Read();");
                return;
            }

            if (string.Equals(systemType.Name, "Guid", StringComparison.Ordinal))
            {
                builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
                builder.AppendLine("                }");
                builder.AppendLine("                if (!global::System.Guid.TryParse(reader.ScalarValue, out var parsedGuid))");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidGuidScalar(reader);");
                builder.AppendLine("                }");
                builder.Append("                ").Append(member.AssignExpression("parsedGuid")).AppendLine(";");
                builder.AppendLine("                reader.Read();");
                return;
            }

            if (string.Equals(systemType.Name, "TimeSpan", StringComparison.Ordinal))
            {
                builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
                builder.AppendLine("                }");
                builder.AppendLine("                if (!global::System.TimeSpan.TryParse(reader.ScalarValue, global::System.Globalization.CultureInfo.InvariantCulture, out var parsedTimeSpan))");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidTimeSpanScalar(reader);");
                builder.AppendLine("                }");
                builder.Append("                ").Append(member.AssignExpression("parsedTimeSpan")).AppendLine(";");
                builder.AppendLine("                reader.Read();");
                return;
            }

            if (string.Equals(systemType.Name, "DateOnly", StringComparison.Ordinal))
            {
                builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
                builder.AppendLine("                }");
                builder.AppendLine("                if (!global::System.DateOnly.TryParse(reader.ScalarValue, global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out var parsedDateOnly))");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDateOnlyScalar(reader);");
                builder.AppendLine("                }");
                builder.Append("                ").Append(member.AssignExpression("parsedDateOnly")).AppendLine(";");
                builder.AppendLine("                reader.Read();");
                return;
            }

            if (string.Equals(systemType.Name, "TimeOnly", StringComparison.Ordinal))
            {
                builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
                builder.AppendLine("                }");
                builder.AppendLine("                if (!global::System.TimeOnly.TryParse(reader.ScalarValue, global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out var parsedTimeOnly))");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidTimeOnlyScalar(reader);");
                builder.AppendLine("                }");
                builder.Append("                ").Append(member.AssignExpression("parsedTimeOnly")).AppendLine(";");
                builder.AppendLine("                reader.Read();");
                return;
            }

            if (string.Equals(systemType.Name, "Half", StringComparison.Ordinal))
            {
                builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
                builder.AppendLine("                }");
                builder.AppendLine("                if (!global::System.Half.TryParse(reader.ScalarValue, global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out var parsedHalf))");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidHalfScalar(reader);");
                builder.AppendLine("                }");
                builder.Append("                ").Append(member.AssignExpression("parsedHalf")).AppendLine(";");
                builder.AppendLine("                reader.Read();");
                return;
            }

            if (string.Equals(systemType.Name, "Int128", StringComparison.Ordinal))
            {
                builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
                builder.AppendLine("                }");
                builder.AppendLine("                if (!global::System.Int128.TryParse(reader.ScalarValue, global::System.Globalization.NumberStyles.Integer, global::System.Globalization.CultureInfo.InvariantCulture, out var parsedInt128))");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidInt128Scalar(reader);");
                builder.AppendLine("                }");
                builder.Append("                ").Append(member.AssignExpression("parsedInt128")).AppendLine(";");
                builder.AppendLine("                reader.Read();");
                return;
            }

            if (string.Equals(systemType.Name, "UInt128", StringComparison.Ordinal))
            {
                builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
                builder.AppendLine("                }");
                builder.AppendLine("                if (!global::System.UInt128.TryParse(reader.ScalarValue, global::System.Globalization.NumberStyles.Integer, global::System.Globalization.CultureInfo.InvariantCulture, out var parsedUInt128))");
                builder.AppendLine("                {");
                builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt128Scalar(reader);");
                builder.AppendLine("                }");
                builder.Append("                ").Append(member.AssignExpression("parsedUInt128")).AppendLine(";");
                builder.AppendLine("                reader.Read();");
                return;
            }
        }

        if (member.Type is INamedTypeSymbol enumType && enumType.TypeKind == TypeKind.Enum)
        {
            var enumTypeName = member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.AppendLine("                if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.AppendLine("                }");
            builder.AppendLine("                var text = reader.ScalarValue ?? string.Empty;");
            builder.Append("                if (global::System.Enum.TryParse<").Append(enumTypeName).AppendLine(">(text, ignoreCase: true, out var parsedEnum))");
            builder.AppendLine("                {");
            builder.Append("                    ").Append(member.AssignExpression("parsedEnum")).AppendLine(";");
            builder.AppendLine("                    reader.Read();");
            builder.AppendLine("                }");
            builder.AppendLine("                else if (global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var numeric))");
            builder.AppendLine("                {");
            builder.Append("                    ").Append(member.AssignExpression($"({enumTypeName})global::System.Enum.ToObject(typeof({enumTypeName}), numeric)")).AppendLine(";");
            builder.AppendLine("                    reader.Read();");
            builder.AppendLine("                }");
            builder.AppendLine("                else");
            builder.AppendLine("                {");
            builder.AppendLine("                    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidEnumScalar(reader, text);");
            builder.AppendLine("                }");
            return;
        }

        if (IsYamlNodeType(member.Type))
        {
            var memberTypeName = member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            EmitReadWithYamlNodeConverter(builder, memberTypeName, "                ", valueExpression =>
            {
                builder.Append("                ").Append(member.AssignExpression(valueExpression)).AppendLine(";");
            });
            return;
        }

        if (TryGetArrayElementType(member.Type, out var arrayElementType))
        {
            var elementTypeName = arrayElementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var memberTypeName = member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append("                if (reader.TryReadAlias<").Append(memberTypeName).AppendLine(">(out var memberAliasValue))");
            builder.AppendLine("                {");
            builder.Append("                    ").Append(member.AssignExpression("memberAliasValue")).AppendLine(";");
            builder.AppendLine("                }");
            builder.AppendLine("                else if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
            builder.AppendLine("                {");
            builder.Append("                    ").Append(member.AssignExpression("default")).AppendLine(";");
            builder.AppendLine("                    reader.Read();");
            builder.AppendLine("                }");
            builder.AppendLine("                else");
            builder.AppendLine("                {");
                builder.AppendLine("                    if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartSequence)");
                builder.AppendLine("                    {");
                    builder.AppendLine("                        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedSequence(reader);");
                builder.AppendLine("                    }");
            builder.AppendLine("                    var memberAnchor = reader.Anchor;");
            builder.AppendLine("                    reader.Read();");
            builder.Append("                    var list = new global::System.Collections.Generic.List<").Append(elementTypeName).AppendLine(">();");
            builder.AppendLine("                    while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
            builder.AppendLine("                    {");
            EmitRecoverableItemRead(builder, sourceGenerationOptions, arrayElementType, indexByType, "element", "list.Add(element);", memberTypeName, "null", indent: "                        ");
            builder.AppendLine("                    }");
            builder.AppendLine("                    reader.Read();");
            builder.AppendLine("                    var array = list.ToArray();");
            builder.AppendLine("                    if (memberAnchor is not null) { reader.RegisterAnchor(memberAnchor, array); }");
            builder.Append("                    ").Append(member.AssignExpression("array")).AppendLine(";");
            builder.AppendLine("                }");
            return;
        }

        if (TryGetSequenceElementType(member.Type, out var sequenceElementType, out var sequenceKind))
        {
            var elementTypeName = sequenceElementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var memberTypeName = member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append("                if (reader.TryReadAlias<").Append(memberTypeName).AppendLine(">(out var memberAliasValue))");
            builder.AppendLine("                {");
            builder.Append("                    ").Append(member.AssignExpression("memberAliasValue")).AppendLine(";");
            builder.AppendLine("                }");
            builder.AppendLine("                else if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
            builder.AppendLine("                {");
            builder.Append("                    ").Append(member.AssignExpression("default")).AppendLine(";");
            builder.AppendLine("                    reader.Read();");
            builder.AppendLine("                }");
            builder.AppendLine("                else");
            builder.AppendLine("                {");
            builder.AppendLine("                    if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartSequence)");
            builder.AppendLine("                    {");
            builder.AppendLine("                        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedSequence(reader);");
            builder.AppendLine("                    }");
            builder.AppendLine("                    var memberAnchor = reader.Anchor;");
            builder.AppendLine("                    reader.Read();");

            switch (sequenceKind)
            {
                case SequenceKind.Set:
                    builder.Append("                    var set = new global::System.Collections.Generic.HashSet<").Append(elementTypeName).AppendLine(">();");
                    builder.AppendLine("                    if (memberAnchor is not null) { reader.RegisterAnchor(memberAnchor, set); }");
                    builder.AppendLine("                    while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("                    {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "set.Add(element);", memberTypeName, "set", indent: "                        ");
                    builder.AppendLine("                    }");
                    builder.AppendLine("                    reader.Read();");
                    builder.Append("                    ").Append(member.AssignExpression("set")).AppendLine(";");
                    builder.AppendLine("                }");
                    return;

                case SequenceKind.ImmutableArray:
                    builder.Append("                    var builderArray = global::System.Collections.Immutable.ImmutableArray.CreateBuilder<").Append(elementTypeName).AppendLine(">();");
                    builder.AppendLine("                    while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("                    {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "builderArray.Add(element);", memberTypeName, "null", indent: "                        ");
                    builder.AppendLine("                    }");
                    builder.AppendLine("                    reader.Read();");
                    builder.AppendLine("                    var immutableArray = builderArray.ToImmutable();");
                    builder.AppendLine("                    if (memberAnchor is not null) { reader.RegisterAnchor(memberAnchor, immutableArray); }");
                    builder.Append("                    ").Append(member.AssignExpression("immutableArray")).AppendLine(";");
                    builder.AppendLine("                }");
                    return;

                case SequenceKind.ImmutableList:
                    builder.Append("                    var builderList = global::System.Collections.Immutable.ImmutableList.CreateBuilder<").Append(elementTypeName).AppendLine(">();");
                    builder.AppendLine("                    while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("                    {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "builderList.Add(element);", memberTypeName, "null", indent: "                        ");
                    builder.AppendLine("                    }");
                    builder.AppendLine("                    reader.Read();");
                    builder.AppendLine("                    var immutableList = builderList.ToImmutable();");
                    builder.AppendLine("                    if (memberAnchor is not null) { reader.RegisterAnchor(memberAnchor, immutableList); }");
                    builder.Append("                    ").Append(member.AssignExpression("immutableList")).AppendLine(";");
                    builder.AppendLine("                }");
                    return;

                case SequenceKind.ImmutableHashSet:
                    builder.Append("                    var builderSet = global::System.Collections.Immutable.ImmutableHashSet.CreateBuilder<").Append(elementTypeName).AppendLine(">();");
                    builder.AppendLine("                    while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("                    {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "builderSet.Add(element);", memberTypeName, "null", indent: "                        ");
                    builder.AppendLine("                    }");
                    builder.AppendLine("                    reader.Read();");
                    builder.AppendLine("                    var immutableSet = builderSet.ToImmutable();");
                    builder.AppendLine("                    if (memberAnchor is not null) { reader.RegisterAnchor(memberAnchor, immutableSet); }");
                    builder.Append("                    ").Append(member.AssignExpression("immutableSet")).AppendLine(";");
                    builder.AppendLine("                }");
                    return;

                case SequenceKind.MutableCollection:
                    builder.Append("                    var collection = new ").Append(memberTypeName).AppendLine("();");
                    builder.AppendLine("                    if (memberAnchor is not null) { reader.RegisterAnchor(memberAnchor, collection); }");
                    builder.AppendLine("                    while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("                    {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "collection.Add(element);", memberTypeName, "collection", indent: "                        ");
                    builder.AppendLine("                    }");
                    builder.AppendLine("                    reader.Read();");
                    builder.Append("                    ").Append(member.AssignExpression("collection")).AppendLine(";");
                    builder.AppendLine("                }");
                    return;

                default:
                    builder.Append("                    var list = new global::System.Collections.Generic.List<").Append(elementTypeName).AppendLine(">();");
                    builder.AppendLine("                    if (memberAnchor is not null) { reader.RegisterAnchor(memberAnchor, list); }");
                    builder.AppendLine("                    while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                    builder.AppendLine("                    {");
                    EmitRecoverableItemRead(builder, sourceGenerationOptions, sequenceElementType, indexByType, "element", "list.Add(element);", memberTypeName, "list", indent: "                        ");
                    builder.AppendLine("                    }");
                    builder.AppendLine("                    reader.Read();");
                    builder.Append("                    ").Append(member.AssignExpression("list")).AppendLine(";");
                    builder.AppendLine("                }");
                    return;
            }
        }

        if (TryGetDictionaryTypes(member.Type, out var dictionaryKeyType, out var dictionaryValueType, out _))
        {
            var keyTypeName = dictionaryKeyType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var valueTypeName = dictionaryValueType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var memberTypeName = member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            if (indexByType.TryGetValue(member.Type, out var dictionaryIndex))
            {
                builder.Append("                ").Append(member.AssignExpression($"ReadValue{dictionaryIndex}(reader, runtimeConverters)")).AppendLine(";");
                return;
            }
            builder.Append("                if (reader.TryReadAlias<").Append(memberTypeName).AppendLine(">(out var memberAliasValue))");
            builder.AppendLine("                {");
            builder.Append("                    ").Append(member.AssignExpression("memberAliasValue")).AppendLine(";");
            builder.AppendLine("                }");
            builder.AppendLine("                else if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
            builder.AppendLine("                {");
            builder.Append("                    ").Append(member.AssignExpression("default")).AppendLine(";");
            builder.AppendLine("                    reader.Read();");
            builder.AppendLine("                }");
            builder.AppendLine("                else");
            builder.AppendLine("                {");
            builder.AppendLine("                    if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartMapping)");
            builder.AppendLine("                    {");
            builder.AppendLine("                        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedMapping(reader);");
            builder.AppendLine("                    }");
            builder.AppendLine("                    var memberAnchor = reader.Anchor;");
            builder.AppendLine("                    reader.Read();");

            var memberDictionaryTypePrefix = GetDictionaryTypePrefix(member.Type);
            var detectsDuplicateKeys = !string.Equals(duplicateKeyHandling, "LastWins", StringComparison.Ordinal);
            if (dictionaryKeyType.SpecialType == SpecialType.System_String)
            {
                builder.Append("                    var dictionary = new ").Append(memberDictionaryTypePrefix).Append("<string, ").Append(valueTypeName)
                    .Append(">(").Append(propertyNameComparerExpression).AppendLine(");");
                builder.Append("                    var dictionaryMergeEnabled = ").Append(mergeEnabledExpression).AppendLine(";");
                builder.AppendLine("                    global::System.Collections.Generic.HashSet<string>? dictionaryExplicitKeys = dictionaryMergeEnabled");
                builder.Append("                        ? new global::System.Collections.Generic.HashSet<string>(").Append(propertyNameComparerExpression).AppendLine(")");
                builder.AppendLine("                        : null;");
                builder.AppendLine("                    global::System.Collections.Generic.HashSet<string>? dictionaryMergedKeys = null;");
                EmitDictionarySeenKeys(builder, duplicateKeyHandling, propertyNameComparerExpression, "dictionarySeenKeys", "                    ");
                builder.AppendLine("                    global::SharpYaml.Serialization.YamlConverter? dictionaryMergeConverter = null;");
            }
            else
            {
                builder.Append("                    var dictionary = new ").Append(memberDictionaryTypePrefix).Append("<").Append(keyTypeName).Append(", ").Append(valueTypeName).AppendLine(">();");
                if (detectsDuplicateKeys)
                {
                    builder.Append("                    global::System.Collections.Generic.HashSet<").Append(keyTypeName).AppendLine(">? dictionaryDroppedKeys = null;");
                }
            }

            builder.AppendLine("                    if (memberAnchor is not null) { reader.RegisterAnchor(memberAnchor, dictionary); }");
            builder.AppendLine("                    while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndMapping)");
            builder.AppendLine("                    {");

            if (dictionaryKeyType.SpecialType == SpecialType.System_String)
            {
                builder.AppendLine("                        if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
                builder.AppendLine("                        {");
                builder.AppendLine("                            throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalarKey(reader);");
                builder.AppendLine("                        }");
                builder.AppendLine("                        var entryKey = reader.ScalarValue ?? string.Empty;");
                builder.AppendLine("                        var entryKeyIsPlain = reader.ScalarStyle == global::SharpYaml.ScalarStyle.Plain;");
                builder.AppendLine("                        reader.Read();");
            }
            else
            {
                EmitReadKnownType(builder, sourceGenerationOptions, dictionaryKeyType, indexByType, "entryKey", "                        ");
                if (dictionaryKeyType.IsReferenceType)
                {
                    builder.AppendLine("                        if (entryKey is null) throw new global::SharpYaml.YamlException(reader.SourceName, reader.Start, reader.End, \"Dictionary key cannot be null.\");");
                }
            }

            if (dictionaryKeyType.SpecialType == SpecialType.System_String)
            {
                builder.AppendLine("                        if (dictionaryMergeEnabled && global::System.String.Equals(entryKey, \"<<\", global::System.StringComparison.Ordinal) && entryKeyIsPlain)");
                builder.AppendLine("                        {");
                builder.AppendLine("                            if (reader.Options.InvalidValueHandling != global::SharpYaml.YamlInvalidValueHandling.FailFast)");
                builder.AppendLine("                            {");
                builder.Append("                                dictionaryMergedKeys ??= new global::System.Collections.Generic.HashSet<string>(").Append(propertyNameComparerExpression).AppendLine(");");
                builder.AppendLine("                            }");
                builder.AppendLine("                            if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
                builder.AppendLine("                            {");
                builder.AppendLine("                                reader.Read();");
                builder.AppendLine("                            }");
                builder.AppendLine("                            else if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.StartMapping || reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Alias)");
                builder.AppendLine("                            {");
                builder.AppendLine("                                dictionaryMergeConverter ??= reader.GetConverter(typeof(global::System.Collections.Generic.Dictionary<string, " + valueTypeName + ">));");
                builder.AppendLine("                                var merged = (global::System.Collections.Generic.Dictionary<string, " + valueTypeName + ">?)dictionaryMergeConverter.Read(reader, typeof(global::System.Collections.Generic.Dictionary<string, " + valueTypeName + ">));");
                builder.AppendLine("                                if (merged is not null)");
                builder.AppendLine("                                {");
                builder.AppendLine("                                    foreach (var pair in merged)");
                builder.AppendLine("                                    {");
                builder.AppendLine("                                        if (dictionaryExplicitKeys is not null && dictionaryExplicitKeys.Contains(pair.Key))");
                builder.AppendLine("                                        {");
                builder.AppendLine("                                            continue;");
                builder.AppendLine("                                        }");
                builder.AppendLine("                                        dictionary[pair.Key] = pair.Value;");
                builder.AppendLine("                                        dictionaryMergedKeys?.Add(pair.Key);");
                builder.AppendLine("                                    }");
                builder.AppendLine("                                }");
                builder.AppendLine("                            }");
                builder.AppendLine("                            else if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.StartSequence)");
                builder.AppendLine("                            {");
                builder.AppendLine("                                reader.Read();");
                builder.AppendLine("                                while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
                builder.AppendLine("                                {");
                builder.AppendLine("                                    if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartMapping && reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Alias)");
                builder.AppendLine("                                    {");
                builder.AppendLine("                                        throw new global::SharpYaml.YamlException(reader.SourceName, reader.Start, reader.End, \"Merge sequence entries must be mappings.\");");
                builder.AppendLine("                                    }");
                builder.AppendLine("                                    dictionaryMergeConverter ??= reader.GetConverter(typeof(global::System.Collections.Generic.Dictionary<string, " + valueTypeName + ">));");
                builder.AppendLine("                                    var merged = (global::System.Collections.Generic.Dictionary<string, " + valueTypeName + ">?)dictionaryMergeConverter.Read(reader, typeof(global::System.Collections.Generic.Dictionary<string, " + valueTypeName + ">));");
                builder.AppendLine("                                    if (merged is not null)");
                builder.AppendLine("                                    {");
                builder.AppendLine("                                        foreach (var pair in merged)");
                builder.AppendLine("                                        {");
                builder.AppendLine("                                            if (dictionaryExplicitKeys is not null && dictionaryExplicitKeys.Contains(pair.Key))");
                builder.AppendLine("                                            {");
                builder.AppendLine("                                                continue;");
                builder.AppendLine("                                            }");
                builder.AppendLine("                                            dictionary[pair.Key] = pair.Value;");
                builder.AppendLine("                                            dictionaryMergedKeys?.Add(pair.Key);");
                builder.AppendLine("                                        }");
                builder.AppendLine("                                    }");
                builder.AppendLine("                                }");
                builder.AppendLine("                                reader.Read();");
                builder.AppendLine("                            }");
                builder.AppendLine("                            else");
                builder.AppendLine("                            {");
                builder.AppendLine("                                throw new global::SharpYaml.YamlException(reader.SourceName, reader.Start, reader.End, \"Merge key value must be a mapping or a sequence of mappings.\");");
                builder.AppendLine("                            }");
                builder.AppendLine("                            continue;");
                builder.AppendLine("                        }");
                builder.AppendLine("                        dictionaryExplicitKeys?.Add(entryKey);");
                builder.AppendLine("                        var dictionaryWasMerged = dictionaryMergedKeys?.Remove(entryKey) == true;");
            }

            if (dictionaryKeyType.SpecialType == SpecialType.System_String)
            {
                if (detectsDuplicateKeys)
                {
                    builder.AppendLine("                        if (dictionarySeenKeys is not null && !dictionarySeenKeys.Add(entryKey))");
                    builder.AppendLine("                        {");
                    EmitDuplicateKeyHandling(builder, duplicateKeyHandling, "entryKey", indent: "                            ");
                    builder.AppendLine("                        }");
                }

                EmitRecoverableItemRead(builder, sourceGenerationOptions, dictionaryValueType, indexByType, "value", "dictionary[entryKey] = value;", memberTypeName, "dictionary", indent: "                        ", recoveredStatement: "if (dictionaryWasMerged) { dictionary.Remove(entryKey); }");
            }
            else
            {
                if (detectsDuplicateKeys)
                {
                    builder.AppendLine("                        if (dictionary.ContainsKey(entryKey) || (dictionaryDroppedKeys is not null && dictionaryDroppedKeys.Contains(entryKey)))");
                    builder.AppendLine("                        {");
                    EmitDuplicateKeyHandling(builder, duplicateKeyHandling, "entryKey.ToString() ?? string.Empty", indent: "                            ");
                    builder.AppendLine("                        }");
                }

                EmitRecoverableItemRead(
                    builder, sourceGenerationOptions, dictionaryValueType, indexByType, "value", "dictionary[entryKey] = value;", memberTypeName, "dictionary", indent: "                        ",
                    recoveredStatement: detectsDuplicateKeys ? "(dictionaryDroppedKeys ??= new global::System.Collections.Generic.HashSet<" + keyTypeName + ">()).Add(entryKey);" : null);
            }
            builder.AppendLine("                    }");
            builder.AppendLine("                    reader.Read();");
            builder.Append("                    ").Append(member.AssignExpression("dictionary")).AppendLine(";");
            builder.AppendLine("                }");
            return;
        }

        if (indexByType.TryGetValue(member.Type, out var typeIndex))
        {
            builder.Append("                ").Append(member.AssignExpression($"ReadValue{typeIndex}(reader, runtimeConverters)")).AppendLine(";");
            return;
        }

        builder.AppendLine("                throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowNotSupported(reader, \"The generated YAML serializer does not support this member type.\");");
    }

    private static void EmitReadObjectMemberValueWithObjectCreationHandling(
        StringBuilder builder,
        MemberModel member,
        string declaringTypeName,
        Dictionary<ITypeSymbol, int> indexByType,
        string readOnlyFallbackStatement,
        string? preferredObjectCreationHandling,
        SourceGenerationOptionsModel sourceGenerationOptions)
    {
        var memberTypeName = member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var explicitPopulate = string.Equals(member.ObjectCreationHandling, "Populate", StringComparison.Ordinal);
        var explicitReplace = string.Equals(member.ObjectCreationHandling, "Replace", StringComparison.Ordinal);
        var canAssign = IsWritableMember(member.Symbol);
        var canPopulateValueType = !member.Type.IsValueType || canAssign;

        if (explicitPopulate)
        {
            EmitPopulateObjectMemberValue(builder, member, memberTypeName, declaringTypeName, indexByType, readOnlyFallbackStatement, canAssign, canPopulateValueType, explicitPopulate: true, indent: "                ", sourceGenerationOptions);
            return;
        }

        if (explicitReplace)
        {
            EmitReplaceObjectMemberValue(builder, member, indexByType, readOnlyFallbackStatement, canAssign, indent: "                ", sourceGenerationOptions);
            return;
        }

        if (string.Equals(preferredObjectCreationHandling, "Populate", StringComparison.Ordinal))
        {
            EmitPopulateObjectMemberValue(builder, member, memberTypeName, declaringTypeName, indexByType, readOnlyFallbackStatement, canAssign, canPopulateValueType, explicitPopulate: false, indent: "                ", sourceGenerationOptions);
            return;
        }

        if (string.Equals(preferredObjectCreationHandling, "Replace", StringComparison.Ordinal))
        {
            EmitReplaceObjectMemberValue(builder, member, indexByType, readOnlyFallbackStatement, canAssign, indent: "                ", sourceGenerationOptions);
            return;
        }

        builder.AppendLine("                if (options.PreferredObjectCreationHandling == global::System.Text.Json.Serialization.JsonObjectCreationHandling.Populate)");
        builder.AppendLine("                {");
        EmitPopulateObjectMemberValue(builder, member, memberTypeName, declaringTypeName, indexByType, readOnlyFallbackStatement, canAssign, canPopulateValueType, explicitPopulate: false, indent: "                    ", sourceGenerationOptions);
        builder.AppendLine("                }");
        builder.AppendLine("                else");
        builder.AppendLine("                {");
        EmitReplaceObjectMemberValue(builder, member, indexByType, readOnlyFallbackStatement, canAssign, indent: "                    ", sourceGenerationOptions);
        builder.AppendLine("                }");
    }

    private static void EmitPopulateObjectMemberValue(
        StringBuilder builder,
        MemberModel member,
        string memberTypeName,
        string declaringTypeName,
        Dictionary<ITypeSymbol, int> indexByType,
        string readOnlyFallbackStatement,
        bool canAssign,
        bool canPopulateValueType,
        bool explicitPopulate,
        string indent,
        SourceGenerationOptionsModel sourceGenerationOptions)
    {
        builder.Append(indent).AppendLine("if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
        builder.Append(indent).AppendLine("{");
        if (canAssign)
        {
            builder.Append(indent).Append("    ").Append(member.AssignExpression("default")).AppendLine(";");
            builder.Append(indent).AppendLine("    reader.Read();");
        }
        else
        {
            builder.Append(indent).AppendLine("    throw new global::System.InvalidOperationException(\"Unable to assign 'null' to the property or field of type '" + memberTypeName + "'.\");");
        }

        builder.Append(indent).AppendLine("}");
        builder.Append(indent).AppendLine("else");
        builder.Append(indent).AppendLine("{");
        // Populate mutable sequences with the same generated element readers as Replace.
        // Runtime collection converters resolve elements through reflection, which loses
        // nested object constructors when trimming/NativeAOT is enabled.
        var generatedSequence = TryGetSequenceElementType(member.Type, out var elementType, out var sequenceKind)
            && (sequenceKind is SequenceKind.List or SequenceKind.Set or SequenceKind.MutableCollection
                || member.Type is INamedTypeSymbol namedSequence && namedSequence.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                    is "global::System.Collections.Generic.IList<T>" or "global::System.Collections.Generic.ICollection<T>")
            && member.AttributeConverterTypeName is null
            && GetYamlConverterAttributeTypeName(member.Type) is null
            && !TryGetStaticOptionsConverterType(sourceGenerationOptions, member.Type, out _, out _);
        var generatedDictionary = TryGetDictionaryTypes(member.Type, out _, out _, out var dictionaryKind)
            && dictionaryKind != DictionaryKind.IReadOnlyDictionary
            && indexByType.ContainsKey(member.Type)
            && member.AttributeConverterTypeName is null
            && GetYamlConverterAttributeTypeName(member.Type) is null
            && !TryGetStaticOptionsConverterType(sourceGenerationOptions, member.Type, out _, out _);
        if (generatedSequence || generatedDictionary)
        {
            builder.Append(indent).Append("    if (!runtimeConverters.TryGetConverter(typeof(").Append(memberTypeName).AppendLine("), out var memberConverter))");
            builder.Append(indent).AppendLine("    {");
            if (generatedSequence)
            {
                EmitPopulateSequenceMember(builder, member, elementType, memberTypeName, indexByType, readOnlyFallbackStatement, canAssign, indent + "        ", sourceGenerationOptions);
            }
            else
            {
                EmitPopulateDictionaryMember(builder, member, memberTypeName, indexByType, readOnlyFallbackStatement, canAssign, indent + "        ", sourceGenerationOptions);
            }
            builder.Append(indent).AppendLine("    }");
            builder.Append(indent).AppendLine("    else");
            builder.Append(indent).AppendLine("    {");
        }
        else
        {
            var attributeConverterTypeName = member.AttributeConverterTypeName ?? GetYamlConverterAttributeTypeName(member.Type);
            if (attributeConverterTypeName is not null)
            {
                builder.Append(indent).Append("    global::SharpYaml.Serialization.YamlConverter memberConverter = new ").Append(attributeConverterTypeName).AppendLine("();");
                builder.Append(indent).AppendLine("    if (memberConverter is global::SharpYaml.Serialization.YamlConverterFactory factory)");
                builder.Append(indent).AppendLine("    {");
                builder.Append(indent).Append("        memberConverter = factory.CreateConverter(typeof(").Append(memberTypeName).AppendLine("), reader.Options);");
                builder.Append(indent).Append("        if (memberConverter is null || !memberConverter.CanConvert(typeof(").Append(memberTypeName).AppendLine(")))");
                builder.Append(indent).AppendLine("        {");
                builder.Append(indent).AppendLine("            throw new global::System.InvalidOperationException(\"Attribute converter factory returned an invalid converter.\");");
                builder.Append(indent).AppendLine("        }");
                builder.Append(indent).AppendLine("    }");
            }
            else if (TryGetStaticOptionsConverterType(sourceGenerationOptions, member.Type, out _, out var converterIndex))
            {
                builder.Append(indent).Append("    global::SharpYaml.Serialization.YamlConverter memberConverter = runtimeConverters.TryGetConverter(typeof(")
                    .Append(memberTypeName).Append("), out var runtimeMemberConverter) ? runtimeMemberConverter! : ")
                    .Append(GetSourceGenerationConverterFieldName(converterIndex)).AppendLine(";");
            }
            else
            {
                builder.Append(indent).Append("    var memberConverter = reader.GetConverter(typeof(").Append(memberTypeName).AppendLine("));");
            }
        }
        if (!canPopulateValueType)
        {
            if (explicitPopulate)
            {
                builder.Append(indent).Append("    throw new global::System.InvalidOperationException(\"Property '").Append(member.Symbol.Name)
                    .Append("' on type '").Append(declaringTypeName)
                    .AppendLine("' is marked with JsonObjectCreationHandling.Populate but is a value type that doesn't have a setter.\");");
            }
            else
            {
                builder.Append(indent).Append("    ").Append(readOnlyFallbackStatement).AppendLine();
            }

            builder.Append(indent).AppendLine("}");
            return;
        }

        builder.Append(indent).Append("    var canPopulateMember = memberConverter!.CanPopulate(typeof(").Append(memberTypeName).AppendLine("));");
        builder.Append(indent).AppendLine("    if (!canPopulateMember)");
        builder.Append(indent).AppendLine("    {");
        if (explicitPopulate)
        {
            builder.Append(indent).Append("        throw new global::System.InvalidOperationException(\"Property '").Append(member.Symbol.Name)
                .Append("' on type '").Append(declaringTypeName)
                .AppendLine("' is marked with JsonObjectCreationHandling.Populate but it doesn't support populating. This can be either because the property type is immutable or it could use a custom converter.\");");
        }
        else if (canAssign)
        {
            EmitReadMemberValueWithCustomConverter(builder, member, indexByType, sourceGenerationOptions);
        }
        else
        {
            builder.Append(indent).Append("        ").Append(readOnlyFallbackStatement).AppendLine();
        }

        builder.Append(indent).AppendLine("    }");
        builder.Append(indent).AppendLine("    else");
        builder.Append(indent).AppendLine("    {");
        if (member.Type.IsValueType)
        {
            builder.Append(indent).Append("        var currentValue = instance.").Append(member.Symbol.Name).AppendLine(";");
            builder.Append(indent).Append("        var populatedValue = memberConverter.Populate(reader, typeof(").Append(memberTypeName).AppendLine("), currentValue);");
            if (canAssign)
            {
                builder.Append(indent).Append("        ").Append(member.AssignExpression("(" + memberTypeName + ")populatedValue!")).AppendLine(";");
            }
        }
        else
        {
            builder.Append(indent).Append("        var currentValue = instance.").Append(member.Symbol.Name).AppendLine(";");
            builder.Append(indent).AppendLine("        if (currentValue is null)");
            builder.Append(indent).AppendLine("        {");
            if (canAssign)
            {
                EmitReadMemberValueWithCustomConverter(builder, member, indexByType, sourceGenerationOptions);
            }
            else
            {
                builder.Append(indent).Append("            ").Append(readOnlyFallbackStatement).AppendLine();
            }
            builder.Append(indent).AppendLine("        }");
            builder.Append(indent).AppendLine("        else");
            builder.Append(indent).AppendLine("        {");
            builder.Append(indent).Append("            var populatedValue = memberConverter.Populate(reader, typeof(").Append(memberTypeName).AppendLine("), currentValue);");
            if (canAssign)
            {
                builder.Append(indent).Append("            ").Append(member.AssignExpression("(" + memberTypeName + ")populatedValue!")).AppendLine(";");
            }
            builder.Append(indent).AppendLine("        }");
        }

        builder.Append(indent).AppendLine("    }");
        if (generatedSequence || generatedDictionary)
        {
            builder.Append(indent).AppendLine("    }");
        }
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitPopulateSequenceMember(
        StringBuilder builder, MemberModel member, ITypeSymbol elementType, string memberTypeName,
        Dictionary<ITypeSymbol, int> indexByType, string readOnlyFallbackStatement, bool canAssign,
        string indent, SourceGenerationOptionsModel sourceGenerationOptions)
    {
        builder.Append(indent).Append("var currentValue = instance.").Append(member.Symbol.Name).AppendLine(";");
        builder.Append(indent).AppendLine("if (currentValue is null)");
        builder.Append(indent).AppendLine("{");
        if (canAssign)
        {
            EmitReadMemberValueWithCustomConverter(builder, member, indexByType, sourceGenerationOptions);
        }
        else
        {
            builder.Append(indent).Append("    ").Append(readOnlyFallbackStatement).AppendLine();
        }
        builder.Append(indent).AppendLine("}");
        builder.Append(indent).Append("else if (reader.TryReadAlias<").Append(memberTypeName).AppendLine(">(out var populatedAlias))");
        builder.Append(indent).AppendLine("{");
        if (canAssign)
        {
            builder.Append(indent).Append("    ").Append(member.AssignExpression("populatedAlias")).AppendLine(";");
        }
        builder.Append(indent).AppendLine("}");
        builder.Append(indent).AppendLine("else");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).AppendLine("    if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.StartSequence)");
        builder.Append(indent).AppendLine("    {");
        builder.Append(indent).AppendLine("        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedSequence(reader);");
        builder.Append(indent).AppendLine("    }");
        builder.Append(indent).AppendLine("    if (reader.Anchor is not null) { reader.RegisterAnchor(reader.Anchor, currentValue); }");
        builder.Append(indent).Append("    var collection = (global::System.Collections.Generic.ICollection<")
            .Append(elementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).AppendLine(">)currentValue;");
        builder.Append(indent).AppendLine("    reader.Read();");
        builder.Append(indent).AppendLine("    while (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.EndSequence)");
        builder.Append(indent).AppendLine("    {");
        EmitRecoverableItemRead(builder, sourceGenerationOptions, elementType, indexByType, "element", "collection.Add(element);", memberTypeName, "currentValue", indent + "        ");
        builder.Append(indent).AppendLine("    }");
        builder.Append(indent).AppendLine("    reader.Read();");
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitPopulateDictionaryMember(
        StringBuilder builder, MemberModel member, string memberTypeName,
        Dictionary<ITypeSymbol, int> indexByType, string readOnlyFallbackStatement, bool canAssign,
        string indent, SourceGenerationOptionsModel sourceGenerationOptions)
    {
        builder.Append(indent).Append("var currentValue = instance.").Append(member.Symbol.Name).AppendLine(";");
        builder.Append(indent).AppendLine("if (currentValue is null)");
        builder.Append(indent).AppendLine("{");
        if (canAssign)
        {
            EmitReadMemberValueWithCustomConverter(builder, member, indexByType, sourceGenerationOptions);
        }
        else
        {
            builder.Append(indent).Append("    ").Append(readOnlyFallbackStatement).AppendLine();
        }
        builder.Append(indent).AppendLine("}");
        builder.Append(indent).AppendLine("else");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).Append("    var populatedValue = ReadValue").Append(indexByType[member.Type]).AppendLine("(reader, runtimeConverters, currentValue);");
        if (canAssign)
        {
            builder.Append(indent).Append("    ").Append(member.AssignExpression("(" + memberTypeName + ")populatedValue!")).AppendLine(";");
        }
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitReplaceObjectMemberValue(
        StringBuilder builder,
        MemberModel member,
        Dictionary<ITypeSymbol, int> indexByType,
        string readOnlyFallbackStatement,
        bool canAssign,
        string indent,
        SourceGenerationOptionsModel sourceGenerationOptions)
    {
        if (canAssign)
        {
            EmitReadMemberValueWithCustomConverter(builder, member, indexByType, sourceGenerationOptions);
        }
        else
        {
            builder.Append(indent).Append(readOnlyFallbackStatement).AppendLine();
        }
    }

    private static void EmitReadMemberValueWithCustomConverter(StringBuilder builder, MemberModel member, Dictionary<ITypeSymbol, int> indexByType, SourceGenerationOptionsModel sourceGenerationOptions)
    {
        if (s_memberReaders is { } readers)
        {
            // The read only depends on the member type and the attribute converter, so members of the same type share one reader.
            var memberTypeName = member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var readerIndex = readers.GetOrAdd(memberTypeName, member.AttributeConverterTypeName, () =>
            {
                var body = new StringBuilder();
                EmitReadMemberValueWithCustomConverterCore(body, member.WithAssignExpression(static rhs => "__memberValue = " + rhs), indexByType, sourceGenerationOptions);
                return body.ToString();
            });
            builder.Append("                ").Append(member.AssignExpression("ReadMemberValue" + readerIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "(reader, runtimeConverters)")).AppendLine(";");
            return;
        }

        EmitReadMemberValueWithCustomConverterCore(builder, member, indexByType, sourceGenerationOptions);
    }

    private static void EmitReadMemberValueWithCustomConverterCore(StringBuilder builder, MemberModel member, Dictionary<ITypeSymbol, int> indexByType, SourceGenerationOptionsModel sourceGenerationOptions)
    {
        var memberTypeName = member.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (member.AttributeConverterTypeName is not null)
        {
            builder.AppendLine("                {");
            builder.Append("                    var attributeConverter = (global::SharpYaml.Serialization.YamlConverter)new ")
                .Append(member.AttributeConverterTypeName).AppendLine("();");
            builder.AppendLine("                    if (attributeConverter is global::SharpYaml.Serialization.YamlConverterFactory factory)");
            builder.AppendLine("                    {");
            builder.AppendLine("                        var converterOptions = reader.Options;");
            builder.Append("                        attributeConverter = factory.CreateConverter(typeof(").Append(memberTypeName).AppendLine("), converterOptions);");
            builder.AppendLine("                        if (attributeConverter is null || !attributeConverter.CanConvert(typeof(" + memberTypeName + ")))");
            builder.AppendLine("                        {");
            builder.AppendLine("                            throw new global::System.InvalidOperationException(\"Attribute converter factory returned an invalid converter.\");");
            builder.AppendLine("                        }");
            builder.AppendLine("                    }");
            builder.Append("                    var untyped = attributeConverter.Read(reader, typeof(").Append(memberTypeName).AppendLine("));");
            builder.AppendLine("                    if (untyped is null)");
            builder.AppendLine("                    {");
            builder.Append("                        ").Append(member.AssignExpression("default")).AppendLine(";");
            builder.AppendLine("                    }");
            builder.AppendLine("                    else");
            builder.AppendLine("                    {");
            builder.Append("                        ").Append(member.AssignExpression($"({memberTypeName})untyped")).AppendLine(";");
            builder.AppendLine("                    }");
            builder.AppendLine("                }");
            return;
        }

        var runtimeSuffix = GetStableIdentifierSuffix(member.Symbol.Name + ":" + memberTypeName);
        var runtimeConverterName = "runtimeConverter" + runtimeSuffix;
        var runtimeValueName = "runtimeValue" + runtimeSuffix;
        builder.AppendLine("                {");
        EmitRuntimeConverterRead(builder, member.Type, memberTypeName, runtimeConverterName, runtimeValueName, "                ", assignmentExpression =>
        {
            builder.Append("                        ").Append(member.AssignExpression(assignmentExpression)).AppendLine(";");
        });
        builder.AppendLine("                else");
        builder.AppendLine("                {");
        if (TryEmitReadWithStaticOptionsConverter(builder, sourceGenerationOptions, member.Type, "                    ", convertedValue =>
        {
            builder.Append("                        ").Append(member.AssignExpression(convertedValue)).AppendLine(";");
        }))
        {
            builder.AppendLine("                }");
            builder.AppendLine("                }");
            return;
        }

        EmitReadMemberValue(builder, member, indexByType, sourceGenerationOptions);
        builder.AppendLine("                }");
        builder.AppendLine("                }");
    }

    private static bool TryEmitWriteScalar(StringBuilder builder, ITypeSymbol typeSymbol, string valueExpression, string indent)
    {
        if (IsBigInteger(typeSymbol))
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(".ToString(global::System.Globalization.CultureInfo.InvariantCulture));");
            return true;
        }
        if (typeSymbol.SpecialType == SpecialType.System_String)
        {
            builder.Append(indent).Append("writer.WriteString(").Append(valueExpression).AppendLine(");");
            return true;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Boolean)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return true;
        }

        if (typeSymbol.SpecialType is SpecialType.System_Byte
            or SpecialType.System_SByte
            or SpecialType.System_Int16
            or SpecialType.System_UInt16
            or SpecialType.System_Int32
            or SpecialType.System_UInt32
            or SpecialType.System_Int64
            or SpecialType.System_UInt64
            or SpecialType.System_Decimal)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return true;
        }

        if (typeSymbol.SpecialType == SpecialType.System_IntPtr)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return true;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UIntPtr)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return true;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Double)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return true;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Single)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return true;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Char)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(");");
            return true;
        }

        if (typeSymbol is INamedTypeSymbol systemType &&
            string.Equals(systemType.ContainingNamespace?.ToDisplayString(), "System", StringComparison.Ordinal))
        {
            if (string.Equals(systemType.Name, "DateTime", StringComparison.Ordinal) ||
                string.Equals(systemType.Name, "DateTimeOffset", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(".ToString(\"O\", global::System.Globalization.CultureInfo.InvariantCulture));");
                return true;
            }

            if (string.Equals(systemType.Name, "Guid", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(".ToString(\"D\"));");
                return true;
            }

            if (string.Equals(systemType.Name, "TimeSpan", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(".ToString(\"c\", global::System.Globalization.CultureInfo.InvariantCulture));");
                return true;
            }

            if (string.Equals(systemType.Name, "DateOnly", StringComparison.Ordinal) ||
                string.Equals(systemType.Name, "TimeOnly", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(".ToString(\"O\", global::System.Globalization.CultureInfo.InvariantCulture));");
                return true;
            }

            if (string.Equals(systemType.Name, "Half", StringComparison.Ordinal) ||
                string.Equals(systemType.Name, "Int128", StringComparison.Ordinal) ||
                string.Equals(systemType.Name, "UInt128", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(".ToString(global::System.Globalization.CultureInfo.InvariantCulture));");
                return true;
            }
        }

        if (typeSymbol is INamedTypeSymbol named && named.TypeKind == TypeKind.Enum)
        {
            builder.Append(indent).Append("writer.WriteScalar(").Append(valueExpression).AppendLine(".ToString());");
            return true;
        }

        return false;
    }

    private static void EmitReadScalar(StringBuilder builder, ITypeSymbol typeSymbol, string valueVarName, string textExpression = "reader.ScalarValue", string indent = "        ")
    {
        // Caller ensures TokenType == Scalar; this helper only parses and assigns into a local variable.
        var spanExpression = "reader";

        if (IsBigInteger(typeSymbol))
        {
            builder.Append(indent).AppendLine("if (!global::SharpYaml.Serialization.YamlScalar.TryParseBigInteger(reader, out var parsedBigInteger))");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidIntegerScalar(reader);");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedBigInteger;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_String)
        {
            builder.Append(indent).Append("var ").Append(valueVarName).Append(" = ").Append(textExpression).AppendLine(" ?? string.Empty;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Boolean)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseBool(").Append(spanExpression).AppendLine(", out var parsedBool))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidBooleanScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedBool;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Int32)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt32(").Append(spanExpression).AppendLine(", out var parsedInt32))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidIntegerScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedInt32;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Int64)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(").Append(spanExpression).AppendLine(", out var parsedInt64))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidIntegerScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedInt64;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UInt32)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt32(").Append(spanExpression).AppendLine(", out var parsedUInt32))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt32Scalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedUInt32;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UInt64)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(").Append(spanExpression).AppendLine(", out var parsedUInt64))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt64Scalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedUInt64;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Byte)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(").Append(spanExpression).AppendLine(", out var parsedByte) || parsedByte > byte.MaxValue)");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidByteScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = (byte)parsedByte;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_SByte)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(").Append(spanExpression).AppendLine(", out var parsedSByte) || parsedSByte is < sbyte.MinValue or > sbyte.MaxValue)");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidSByteScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = (sbyte)parsedSByte;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Int16)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(").Append(spanExpression).AppendLine(", out var parsedInt16) || parsedInt16 is < short.MinValue or > short.MaxValue)");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidInt16Scalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = (short)parsedInt16;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UInt16)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(").Append(spanExpression).AppendLine(", out var parsedUInt16) || parsedUInt16 > ushort.MaxValue)");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt16Scalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = (ushort)parsedUInt16;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Double)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseDouble(").Append(spanExpression).AppendLine(", out var parsedDouble))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidFloatScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedDouble;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Single)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseDouble(").Append(spanExpression).AppendLine(", out var parsedSingle))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidFloatScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = (float)parsedSingle;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Decimal)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseDecimal(").Append(spanExpression).AppendLine(", out var parsedDecimal))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDecimalScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedDecimal;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_IntPtr)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(").Append(spanExpression).AppendLine(", out var parsedIntPtr))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidNIntScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = (nint)parsedIntPtr;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UIntPtr)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(").Append(spanExpression).AppendLine(", out var parsedUIntPtr))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidNUIntScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = (nuint)parsedUIntPtr;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Char)
        {
            builder.Append(indent).Append("var textChar = ").Append(textExpression).AppendLine(" ?? string.Empty;");
            builder.Append(indent).AppendLine("if (textChar.Length != 1) { throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidCharScalar(reader, textChar); }");
            builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = textChar[0];");
            return;
        }

        if (typeSymbol is INamedTypeSymbol systemType &&
            string.Equals(systemType.ContainingNamespace?.ToDisplayString(), "System", StringComparison.Ordinal))
        {
            if (string.Equals(systemType.Name, "DateTime", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.DateTime.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.RoundtripKind, out var parsedDateTime))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDateTimeScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedDateTime;");
                return;
            }

            if (string.Equals(systemType.Name, "DateTimeOffset", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.DateTimeOffset.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.RoundtripKind, out var parsedDateTimeOffset))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDateTimeOffsetScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedDateTimeOffset;");
                return;
            }

            if (string.Equals(systemType.Name, "Guid", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.Guid.TryParse(").Append(textExpression).AppendLine(", out var parsedGuid))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidGuidScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedGuid;");
                return;
            }

            if (string.Equals(systemType.Name, "TimeSpan", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.TimeSpan.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.CultureInfo.InvariantCulture, out var parsedTimeSpan))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidTimeSpanScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedTimeSpan;");
                return;
            }

            if (string.Equals(systemType.Name, "DateOnly", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.DateOnly.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out var parsedDateOnly))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDateOnlyScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedDateOnly;");
                return;
            }

            if (string.Equals(systemType.Name, "TimeOnly", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.TimeOnly.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out var parsedTimeOnly))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidTimeOnlyScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedTimeOnly;");
                return;
            }

            if (string.Equals(systemType.Name, "Half", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.Half.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out var parsedHalf))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidHalfScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedHalf;");
                return;
            }

            if (string.Equals(systemType.Name, "Int128", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.Int128.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.NumberStyles.Integer, global::System.Globalization.CultureInfo.InvariantCulture, out var parsedInt128))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidInt128Scalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedInt128;");
                return;
            }

            if (string.Equals(systemType.Name, "UInt128", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.UInt128.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.NumberStyles.Integer, global::System.Globalization.CultureInfo.InvariantCulture, out var parsedUInt128))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt128Scalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append("var ").Append(valueVarName).AppendLine(" = parsedUInt128;");
                return;
            }
        }

        if (typeSymbol is INamedTypeSymbol named && named.TypeKind == TypeKind.Enum)
        {
            var enumTypeName = named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append(indent).Append("var enumText = ").Append(textExpression).AppendLine(" ?? string.Empty;");
            builder.Append(indent).Append(enumTypeName).Append(' ').Append(valueVarName).AppendLine(";");
            builder.Append(indent).Append("if (global::System.Enum.TryParse<").Append(enumTypeName).AppendLine(">(enumText, ignoreCase: true, out var parsedEnum))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).Append("    ").Append(valueVarName).AppendLine(" = parsedEnum;");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).AppendLine("else if (global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var numeric))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).Append("    ").Append(valueVarName).Append(" = (").Append(enumTypeName).AppendLine(")global::System.Enum.ToObject(typeof(" + enumTypeName + "), numeric);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).AppendLine("else");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidEnumScalar(reader, enumText);");
            builder.Append(indent).AppendLine("}");
            return;
        }

        builder.Append(indent).AppendLine("throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowNotSupported(reader, \"The generated YAML serializer does not support this scalar type.\");");
    }

    private static void EmitReadScalarAssignment(StringBuilder builder, ITypeSymbol typeSymbol, string targetExpression, string textExpression = "reader.ScalarValue", string indent = "        ")
    {
        // Caller ensures TokenType == Scalar; this helper only parses and assigns into an existing local variable.
        var spanExpression = textExpression + ".AsSpan()";

        if (IsBigInteger(typeSymbol))
        {
            builder.Append(indent).AppendLine("if (!global::SharpYaml.Serialization.YamlScalar.TryParseBigInteger(reader, out var parsedBigInteger))");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidIntegerScalar(reader);");
            builder.Append(indent).Append(targetExpression).AppendLine(" = parsedBigInteger;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_String)
        {
            builder.Append(indent).Append(targetExpression).Append(" = ").Append(textExpression).AppendLine(" ?? string.Empty;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Boolean)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseBool(").Append(spanExpression).AppendLine(", out var parsedBool))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidBooleanScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = parsedBool;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Int32)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt32(").Append(spanExpression).AppendLine(", out var parsedInt32))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidIntegerScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = parsedInt32;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Int64)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(").Append(spanExpression).AppendLine(", out var parsedInt64))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidIntegerScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = parsedInt64;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UInt32)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt32(").Append(spanExpression).AppendLine(", out var parsedUInt32))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt32Scalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = parsedUInt32;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UInt64)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(").Append(spanExpression).AppendLine(", out var parsedUInt64))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt64Scalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = parsedUInt64;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Byte)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(").Append(spanExpression).AppendLine(", out var parsedByte) || parsedByte > byte.MaxValue)");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidByteScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = (byte)parsedByte;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_SByte)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(").Append(spanExpression).AppendLine(", out var parsedSByte) || parsedSByte is < sbyte.MinValue or > sbyte.MaxValue)");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidSByteScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = (sbyte)parsedSByte;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Int16)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(").Append(spanExpression).AppendLine(", out var parsedInt16) || parsedInt16 is < short.MinValue or > short.MaxValue)");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidInt16Scalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = (short)parsedInt16;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UInt16)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(").Append(spanExpression).AppendLine(", out var parsedUInt16) || parsedUInt16 > ushort.MaxValue)");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt16Scalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = (ushort)parsedUInt16;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Double)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseDouble(").Append(spanExpression).AppendLine(", out var parsedDouble))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidFloatScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = parsedDouble;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Single)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseDouble(").Append(spanExpression).AppendLine(", out var parsedSingle))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidFloatScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = (float)parsedSingle;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Decimal)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseDecimal(").Append(spanExpression).AppendLine(", out var parsedDecimal))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDecimalScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = parsedDecimal;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_IntPtr)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseInt64(").Append(spanExpression).AppendLine(", out var parsedIntPtr))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidNIntScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = (nint)parsedIntPtr;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_UIntPtr)
        {
            builder.Append(indent).Append("if (!global::SharpYaml.Serialization.YamlScalar.TryParseUInt64(").Append(spanExpression).AppendLine(", out var parsedUIntPtr))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidNUIntScalar(reader);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).Append(targetExpression).AppendLine(" = (nuint)parsedUIntPtr;");
            return;
        }

        if (typeSymbol.SpecialType == SpecialType.System_Char)
        {
            builder.Append(indent).Append("var textChar = ").Append(textExpression).AppendLine(" ?? string.Empty;");
            builder.Append(indent).AppendLine("if (textChar.Length != 1) { throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidCharScalar(reader, textChar); }");
            builder.Append(indent).Append(targetExpression).AppendLine(" = textChar[0];");
            return;
        }

        if (typeSymbol is INamedTypeSymbol systemType &&
            string.Equals(systemType.ContainingNamespace?.ToDisplayString(), "System", StringComparison.Ordinal))
        {
            if (string.Equals(systemType.Name, "DateTime", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.DateTime.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.RoundtripKind, out var parsedDateTime))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDateTimeScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append(targetExpression).AppendLine(" = parsedDateTime;");
                return;
            }

            if (string.Equals(systemType.Name, "DateTimeOffset", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.DateTimeOffset.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.RoundtripKind, out var parsedDateTimeOffset))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDateTimeOffsetScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append(targetExpression).AppendLine(" = parsedDateTimeOffset;");
                return;
            }

            if (string.Equals(systemType.Name, "Guid", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.Guid.TryParse(").Append(textExpression).AppendLine(", out var parsedGuid))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidGuidScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append(targetExpression).AppendLine(" = parsedGuid;");
                return;
            }

            if (string.Equals(systemType.Name, "TimeSpan", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.TimeSpan.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.CultureInfo.InvariantCulture, out var parsedTimeSpan))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidTimeSpanScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append(targetExpression).AppendLine(" = parsedTimeSpan;");
                return;
            }

            if (string.Equals(systemType.Name, "DateOnly", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.DateOnly.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out var parsedDateOnly))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidDateOnlyScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append(targetExpression).AppendLine(" = parsedDateOnly;");
                return;
            }

            if (string.Equals(systemType.Name, "TimeOnly", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.TimeOnly.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.CultureInfo.InvariantCulture, global::System.Globalization.DateTimeStyles.None, out var parsedTimeOnly))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidTimeOnlyScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append(targetExpression).AppendLine(" = parsedTimeOnly;");
                return;
            }

            if (string.Equals(systemType.Name, "Half", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.Half.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out var parsedHalf))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidHalfScalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append(targetExpression).AppendLine(" = parsedHalf;");
                return;
            }

            if (string.Equals(systemType.Name, "Int128", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.Int128.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.NumberStyles.Integer, global::System.Globalization.CultureInfo.InvariantCulture, out var parsedInt128))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidInt128Scalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append(targetExpression).AppendLine(" = parsedInt128;");
                return;
            }

            if (string.Equals(systemType.Name, "UInt128", StringComparison.Ordinal))
            {
                builder.Append(indent).Append("if (!global::System.UInt128.TryParse(").Append(textExpression).AppendLine(", global::System.Globalization.NumberStyles.Integer, global::System.Globalization.CultureInfo.InvariantCulture, out var parsedUInt128))");
                builder.Append(indent).AppendLine("{");
                builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidUInt128Scalar(reader);");
                builder.Append(indent).AppendLine("}");
                builder.Append(indent).Append(targetExpression).AppendLine(" = parsedUInt128;");
                return;
            }
        }

        if (typeSymbol is INamedTypeSymbol named && named.TypeKind == TypeKind.Enum)
        {
            var enumTypeName = named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append(indent).Append("var enumText = ").Append(textExpression).AppendLine(" ?? string.Empty;");
            builder.Append(indent).Append("if (global::System.Enum.TryParse<").Append(enumTypeName).AppendLine(">(enumText, ignoreCase: true, out var parsedEnum))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).Append("    ").Append(targetExpression).AppendLine(" = parsedEnum;");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).AppendLine("else if (global::SharpYaml.Serialization.YamlScalar.TryParseInt64(reader, out var numeric))");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).Append("    ").Append(targetExpression).Append(" = (").Append(enumTypeName).AppendLine(")global::System.Enum.ToObject(typeof(" + enumTypeName + "), numeric);");
            builder.Append(indent).AppendLine("}");
            builder.Append(indent).AppendLine("else");
            builder.Append(indent).AppendLine("{");
            builder.Append(indent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowInvalidEnumScalar(reader, enumText);");
            builder.Append(indent).AppendLine("}");
            return;
        }

        builder.Append(indent).AppendLine("throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowNotSupported(reader, \"The generated YAML serializer does not support this scalar type.\");");
    }

    private static bool TryGetArrayElementType(ITypeSymbol type, out ITypeSymbol elementType)
    {
        if (type is IArrayTypeSymbol arrayType && arrayType.Rank == 1)
        {
            elementType = arrayType.ElementType;
            return true;
        }

        elementType = null!;
        return false;
    }

    private static bool TryGetListElementType(ITypeSymbol type, out ITypeSymbol elementType)
    {
        if (type is INamedTypeSymbol named
            && named.IsGenericType
            && string.Equals(named.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), "global::System.Collections.Generic.List<T>", StringComparison.Ordinal)
            && named.TypeArguments.Length == 1)
        {
            elementType = named.TypeArguments[0];
            return true;
        }

        elementType = null!;
        return false;
    }

    private enum SequenceKind
    {
        List,
        Enumerable,
        MutableCollection,
        Set,
        ImmutableArray,
        ImmutableList,
        ImmutableHashSet,
    }

    private static bool TryGetSequenceElementType(ITypeSymbol type, out ITypeSymbol elementType, out SequenceKind kind)
    {
        if (TryGetListElementType(type, out elementType))
        {
            kind = SequenceKind.List;
            return true;
        }

        if (type is INamedTypeSymbol named
            && named.IsGenericType
            && named.TypeArguments.Length == 1)
        {
            var constructed = named.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            if (string.Equals(constructed, "global::System.Collections.Generic.IEnumerable<T>", StringComparison.Ordinal) ||
                string.Equals(constructed, "global::System.Collections.Generic.IReadOnlyList<T>", StringComparison.Ordinal) ||
                string.Equals(constructed, "global::System.Collections.Generic.IReadOnlyCollection<T>", StringComparison.Ordinal) ||
                string.Equals(constructed, "global::System.Collections.Generic.IList<T>", StringComparison.Ordinal) ||
                string.Equals(constructed, "global::System.Collections.Generic.ICollection<T>", StringComparison.Ordinal))
            {
                elementType = named.TypeArguments[0];
                kind = SequenceKind.Enumerable;
                return true;
            }

            if (string.Equals(constructed, "global::System.Collections.Generic.HashSet<T>", StringComparison.Ordinal) ||
                string.Equals(constructed, "global::System.Collections.Generic.ISet<T>", StringComparison.Ordinal))
            {
                elementType = named.TypeArguments[0];
                kind = SequenceKind.Set;
                return true;
            }

            if (string.Equals(constructed, "global::System.Collections.Immutable.ImmutableArray<T>", StringComparison.Ordinal))
            {
                elementType = named.TypeArguments[0];
                kind = SequenceKind.ImmutableArray;
                return true;
            }

            if (string.Equals(constructed, "global::System.Collections.Immutable.ImmutableList<T>", StringComparison.Ordinal))
            {
                elementType = named.TypeArguments[0];
                kind = SequenceKind.ImmutableList;
                return true;
            }

            if (string.Equals(constructed, "global::System.Collections.Immutable.ImmutableHashSet<T>", StringComparison.Ordinal))
            {
                elementType = named.TypeArguments[0];
                kind = SequenceKind.ImmutableHashSet;
                return true;
            }
        }

        if (TryGetMutableCollectionElementType(type, out elementType))
        {
            kind = SequenceKind.MutableCollection;
            return true;
        }

        elementType = null!;
        kind = default;
        return false;
    }

    private static bool TryGetMutableCollectionElementType(ITypeSymbol type, out ITypeSymbol elementType)
    {
        elementType = null!;

        if (type is not INamedTypeSymbol named ||
            named.TypeKind != TypeKind.Class ||
            named.IsAbstract ||
            named.InstanceConstructors.All(static constructor => constructor.Parameters.Length != 0 || constructor.DeclaredAccessibility != Accessibility.Public))
        {
            return false;
        }

        ITypeSymbol? matchedElementType = null;
        foreach (var interfaceType in named.AllInterfaces)
        {
            var constructed = interfaceType.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            if (string.Equals(constructed, "global::System.Collections.IDictionary", StringComparison.Ordinal) ||
                string.Equals(constructed, "global::System.Collections.Generic.IDictionary<TKey, TValue>", StringComparison.Ordinal) ||
                string.Equals(constructed, "global::System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>", StringComparison.Ordinal))
            {
                return false;
            }

            if (!string.Equals(constructed, "global::System.Collections.Generic.ICollection<T>", StringComparison.Ordinal) ||
                interfaceType.TypeArguments.Length != 1)
            {
                continue;
            }

            var currentElementType = interfaceType.TypeArguments[0];
            if (matchedElementType is not null && !SymbolEqualityComparer.Default.Equals(matchedElementType, currentElementType))
            {
                return false;
            }

            matchedElementType = currentElementType;
        }

        if (matchedElementType is null)
        {
            return false;
        }

        elementType = matchedElementType;
        return true;
    }

    private static bool TryGetDictionaryValueType(ITypeSymbol type, out ITypeSymbol valueType)
    {
        if (type is INamedTypeSymbol named
            && named.IsGenericType
            && string.Equals(named.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), "global::System.Collections.Generic.Dictionary<TKey, TValue>", StringComparison.Ordinal)
            && named.TypeArguments.Length == 2
            && named.TypeArguments[0].SpecialType == SpecialType.System_String)
        {
            valueType = named.TypeArguments[1];
            return true;
        }

        valueType = null!;
        return false;
    }

    private enum DictionaryKind
    {
        Dictionary,
        IDictionary,
        IReadOnlyDictionary,
        OrderedDictionary,
    }

    private static bool TryGetDictionaryTypes(ITypeSymbol type, out ITypeSymbol keyType, out ITypeSymbol valueType, out DictionaryKind kind)
    {
        if (type is INamedTypeSymbol named
            && named.IsGenericType
            && named.TypeArguments.Length == 2)
        {
            var constructed = named.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            if (string.Equals(constructed, "global::System.Collections.Generic.Dictionary<TKey, TValue>", StringComparison.Ordinal))
            {
                keyType = named.TypeArguments[0];
                valueType = named.TypeArguments[1];
                kind = DictionaryKind.Dictionary;
                return true;
            }

            if (string.Equals(constructed, "global::System.Collections.Generic.IDictionary<TKey, TValue>", StringComparison.Ordinal))
            {
                keyType = named.TypeArguments[0];
                valueType = named.TypeArguments[1];
                kind = DictionaryKind.IDictionary;
                return true;
            }

            if (string.Equals(constructed, "global::System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>", StringComparison.Ordinal))
            {
                keyType = named.TypeArguments[0];
                valueType = named.TypeArguments[1];
                kind = DictionaryKind.IReadOnlyDictionary;
                return true;
            }

            if (string.Equals(constructed, "global::System.Collections.Generic.OrderedDictionary<TKey, TValue>", StringComparison.Ordinal))
            {
                keyType = named.TypeArguments[0];
                valueType = named.TypeArguments[1];
                kind = DictionaryKind.OrderedDictionary;
                return true;
            }
        }

        keyType = null!;
        valueType = null!;
        kind = default;
        return false;
    }

    private static string GetDictionaryTypePrefix(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol named && named.IsGenericType)
        {
            var constructed = named.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            if (string.Equals(constructed, "global::System.Collections.Generic.OrderedDictionary<TKey, TValue>", StringComparison.Ordinal))
            {
                return "global::System.Collections.Generic.OrderedDictionary";
            }
        }
        return "global::System.Collections.Generic.Dictionary";
    }

    private static bool IsSupportedDictionaryKeyType(ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_String)
        {
            return true;
        }

        if (type is INamedTypeSymbol enumType && enumType.TypeKind == TypeKind.Enum)
        {
            return true;
        }

        return IsKnownScalar(type) || IsUntypedObject(type) || IsYamlNodeType(type) ||
            type is IArrayTypeSymbol || TryGetSequenceElementType(type, out _, out _) ||
            TryGetDictionaryTypes(type, out _, out _, out _) || type.TypeKind is TypeKind.Class or TypeKind.Struct;
    }

    private static bool TryEmitWriteWithStaticOptionsConverter(
        StringBuilder builder,
        SourceGenerationOptionsModel sourceGenerationOptions,
        ITypeSymbol typeSymbol,
        string valueExpression,
        string indent,
        bool emitReturn)
    {
        if (!TryGetStaticOptionsConverterType(sourceGenerationOptions, typeSymbol, out _, out var converterIndex))
        {
            return false;
        }

        builder.Append(indent)
            .Append(GetSourceGenerationConverterFieldName(converterIndex))
            .Append(".Write(writer, ")
            .Append(valueExpression)
            .AppendLine(");");
        if (emitReturn)
        {
            builder.Append(indent).AppendLine("return;");
        }

        return true;
    }

    private static void EmitWriteWithRuntimeCustomConverter(
        StringBuilder builder,
        ITypeSymbol typeSymbol,
        string typeName,
        string valueExpression,
        string indent,
        bool emitReturn,
        string variableSuffix)
    {
        var runtimeConverterName = "runtimeConverter" + variableSuffix;
        builder.Append(indent).AppendLine("{");
        EmitRuntimeConverterWrite(builder, typeSymbol, typeName, valueExpression, runtimeConverterName, indent, emitReturn);
        builder.Append(indent).AppendLine("}");
    }

    /// <summary>
    /// Emits <c>if (runtimeConverters.TryGetConverter(typeof(typeName), out var runtimeConverterName)) { ... }</c>
    /// dispatching to the resolved converter's <c>Write</c>.
    /// </summary>
    /// <remarks>
    /// When <paramref name="typeSymbol"/> is <see cref="Nullable{T}"/>, the resolved converter may have matched
    /// only by having been registered for the underlying, non-nullable type rather than the nullable type itself.
    /// Such a converter's
    /// sealed <c>Write(YamlWriter, object?)</c> unboxes straight to the non-nullable type, which throws on a
    /// null value, so null is written directly instead of calling into it in that case. A converter actually
    /// declared against the nullable type is unaffected and keeps handling null itself, as before.
    /// </remarks>
    private static void EmitRuntimeConverterWrite(
        StringBuilder builder,
        ITypeSymbol typeSymbol,
        string typeName,
        string valueExpression,
        string runtimeConverterName,
        string indent,
        bool emitReturn)
    {
        var isNullableType = typeSymbol is INamedTypeSymbol namedType && namedType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        builder.Append(indent).Append("if (runtimeConverters.TryGetConverter(typeof(").Append(typeName).Append("), out var ").Append(runtimeConverterName).AppendLine("))");
        builder.Append(indent).AppendLine("{");
        if (isNullableType)
        {
            builder.Append(indent).Append("    if (!").Append(valueExpression).Append(".HasValue && !").Append(runtimeConverterName).Append(".CanConvert(typeof(").Append(typeName).AppendLine(")))");
            builder.Append(indent).AppendLine("    {");
            builder.Append(indent).AppendLine("        writer.WriteNullValue();");
            builder.Append(indent).AppendLine("    }");
            builder.Append(indent).AppendLine("    else");
            builder.Append(indent).AppendLine("    {");
            builder.Append(indent).Append("        ").Append(runtimeConverterName).Append(".Write(writer, ").Append(valueExpression).AppendLine(");");
            builder.Append(indent).AppendLine("    }");
        }
        else
        {
            builder.Append(indent).Append("    ").Append(runtimeConverterName).Append(".Write(writer, ").Append(valueExpression).AppendLine(");");
        }

        if (emitReturn)
        {
            builder.Append(indent).AppendLine("    return;");
        }

        builder.Append(indent).AppendLine("}");
    }

    /// <summary>
    /// Emits <c>if (runtimeConverters.TryGetConverter(typeof(typeName), out var runtimeConverterName)) { ... }</c>
    /// dispatching to the resolved converter's <c>Read</c>, assigning the result via <paramref name="emitAssignment"/>.
    /// </summary>
    /// <remarks>
    /// Mirrors <see cref="EmitRuntimeConverterWrite"/>: when <paramref name="typeSymbol"/> is <see cref="Nullable{T}"/>
    /// and the resolved converter only matched by its underlying, non-nullable type, a null scalar is consumed
    /// and assigned as default
    /// directly rather than calling into the converter's <c>Read</c>, which has no knowledge of null for its
    /// declared (non-nullable) type. A converter actually declared against the nullable type is unaffected and
    /// keeps handling null itself, as before.
    /// </remarks>
    private static void EmitRuntimeConverterRead(
        StringBuilder builder,
        ITypeSymbol typeSymbol,
        string typeName,
        string runtimeConverterName,
        string runtimeValueName,
        string indent,
        Action<string> emitAssignment)
    {
        var isNullableType = typeSymbol is INamedTypeSymbol namedType && namedType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        builder.Append(indent).Append("if (runtimeConverters.TryGetConverter(typeof(").Append(typeName).Append("), out var ").Append(runtimeConverterName).AppendLine("))");
        builder.Append(indent).AppendLine("{");
        if (isNullableType)
        {
            builder.Append(indent).Append("    if (reader.TokenType == global::SharpYaml.Serialization.YamlTokenType.Scalar && global::SharpYaml.Serialization.YamlScalar.IsNull(reader) && !")
                .Append(runtimeConverterName).Append(".CanConvert(typeof(").Append(typeName).AppendLine(")))");
            builder.Append(indent).AppendLine("    {");
            // Read() must happen before emitAssignment, since some call sites assign via a `return` statement,
            // which would make a trailing Read() unreachable.
            builder.Append(indent).AppendLine("        reader.Read();");
            emitAssignment("default");
            builder.Append(indent).AppendLine("    }");
            builder.Append(indent).AppendLine("    else");
            builder.Append(indent).AppendLine("    {");
            var underlyingTypeName = ((INamedTypeSymbol)typeSymbol).TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            builder.Append(indent).Append("        var ").Append(runtimeValueName).Append(" = ").Append(runtimeConverterName)
                .Append(".Read(reader, ").Append(runtimeConverterName).Append(".CanConvert(typeof(").Append(typeName).Append(")) ? typeof(")
                .Append(typeName).Append(") : typeof(").Append(underlyingTypeName).AppendLine("));");
            emitAssignment(runtimeValueName + " is null ? default : (" + typeName + ")" + runtimeValueName);
            builder.Append(indent).AppendLine("    }");
        }
        else
        {
            builder.Append(indent).Append("    var ").Append(runtimeValueName).Append(" = ").Append(runtimeConverterName).Append(".Read(reader, typeof(").Append(typeName).AppendLine("));");
            emitAssignment(runtimeValueName + " is null ? default : (" + typeName + ")" + runtimeValueName);
        }

        builder.Append(indent).AppendLine("}");
    }

    private static bool TryEmitReadWithStaticOptionsConverter(
        StringBuilder builder,
        SourceGenerationOptionsModel sourceGenerationOptions,
        ITypeSymbol typeSymbol,
        string indent,
        Action<string> emitAssignment)
    {
        if (!TryGetStaticOptionsConverterType(sourceGenerationOptions, typeSymbol, out _, out var converterIndex))
        {
            return false;
        }

        emitAssignment(GetSourceGenerationConverterFieldName(converterIndex) + ".Read(reader)");
        return true;
    }

    private static void EmitReadWithRuntimeCustomConverter(
        StringBuilder builder,
        ITypeSymbol typeSymbol,
        string typeName,
        string indent,
        string variableSuffix,
        Action<string> emitAssignment)
    {
        var runtimeConverterName = "runtimeConverter" + variableSuffix;
        var runtimeValueName = "runtimeValue" + variableSuffix;
        builder.Append(indent).AppendLine("{");
        EmitRuntimeConverterRead(builder, typeSymbol, typeName, runtimeConverterName, runtimeValueName, indent, emitAssignment);
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitWriteKnownType(StringBuilder builder, SourceGenerationOptionsModel sourceGenerationOptions, ITypeSymbol typeSymbol, Dictionary<ITypeSymbol, int> indexByType, string valueExpression, string indent)
    {
        var typeName = typeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        builder.Append(indent).AppendLine("{");
        var innerIndent = indent + "    ";
        var runtimeSuffix = GetStableIdentifierSuffix("write:" + typeName + ":" + valueExpression + ":" + indent.Length.ToString(global::System.Globalization.CultureInfo.InvariantCulture));
        var runtimeConverterName = "runtimeConverter" + runtimeSuffix;
        EmitRuntimeConverterWrite(builder, typeSymbol, typeName, valueExpression, runtimeConverterName, innerIndent, emitReturn: false);
        builder.Append(innerIndent).AppendLine("else");
        builder.Append(innerIndent).AppendLine("{");
        var bodyIndent = innerIndent + "    ";
        if (TryEmitWriteWithStaticOptionsConverter(builder, sourceGenerationOptions, typeSymbol, valueExpression, bodyIndent, emitReturn: false))
        {
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        if (IsYamlNodeType(typeSymbol))
        {
            EmitWriteWithYamlNodeConverter(builder, typeName, valueExpression, bodyIndent);
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        if (IsUntypedObject(typeSymbol))
        {
            EmitWriteWithUntypedObjectConverter(builder, valueExpression, bodyIndent);
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        if (TryEmitWriteScalar(builder, typeSymbol, valueExpression, bodyIndent))
        {
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        if (indexByType.TryGetValue(typeSymbol, out var typeIndex))
        {
            builder.Append(bodyIndent).Append("WriteValue").Append(typeIndex).Append("(writer, ").Append(valueExpression).AppendLine(", runtimeConverters);");
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        builder.Append(bodyIndent).AppendLine("throw new global::System.NotSupportedException(\"The generated YAML serializer does not support this element type.\");");
        builder.Append(innerIndent).AppendLine("}");
        builder.Append(indent).AppendLine("}");
    }

    /// <summary>
    /// Emits the read of one collection item, a sequence element or a dictionary value, together with the statement
    /// that stores it, so that an item its converter rejects before consuming it is reported through
    /// <c>RecoverInvalidItem</c> and dropped under <c>YamlInvalidValueHandling</c> modes other than <c>FailFast</c>, as
    /// <c>ReadMember</c> does for a member value. The store statement sits inside the <c>try</c> because the item local
    /// is declared there; once the read succeeded the reader has moved on, so nothing the store throws passes the
    /// filter.
    /// </summary>
    private static void EmitRecoverableItemRead(
        StringBuilder builder,
        SourceGenerationOptionsModel sourceGenerationOptions,
        ITypeSymbol itemType,
        Dictionary<ITypeSymbol, int> indexByType,
        string itemVarName,
        string storeStatement,
        string collectionTypeName,
        string instanceExpression,
        string indent,
        string? recoveredStatement = null)
    {
        builder.Append(indent).AppendLine("var itemTokenType = reader.TokenType;");
        builder.Append(indent).AppendLine("var itemStart = reader.Start;");
        builder.Append(indent).AppendLine("try");
        builder.Append(indent).AppendLine("{");
        EmitReadKnownType(builder, sourceGenerationOptions, itemType, indexByType, itemVarName, indent + "    ");
        builder.Append(indent).Append("    ").AppendLine(storeStatement);
        builder.Append(indent).AppendLine("}");
        builder.Append(indent).AppendLine("catch (global::SharpYaml.YamlException exception) when (CanRecoverInvalidValue(reader, exception, itemTokenType, itemStart))");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).Append("    RecoverInvalidItem(reader, exception, typeof(").Append(collectionTypeName).Append("), ").Append(instanceExpression)
            .Append(", typeof(").Append(itemType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).AppendLine("));");
        if (recoveredStatement is not null)
        {
            builder.Append(indent).Append("    ").AppendLine(recoveredStatement);
        }

        builder.Append(indent).AppendLine("}");
    }

    private static void EmitReadKnownType(StringBuilder builder, SourceGenerationOptionsModel sourceGenerationOptions, ITypeSymbol typeSymbol, Dictionary<ITypeSymbol, int> indexByType, string valueVarName, string indent)
    {
        var typeName = typeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        builder.Append(indent).Append("var ").Append(valueVarName).Append(" = default(").Append(typeName).AppendLine(");");
        builder.Append(indent).AppendLine("{");
        var innerIndent = indent + "    ";
        var runtimeSuffix = GetStableIdentifierSuffix("read:" + typeName + ":" + valueVarName + ":" + indent.Length.ToString(global::System.Globalization.CultureInfo.InvariantCulture));
        var runtimeConverterName = "runtimeConverter" + runtimeSuffix;
        var runtimeValueName = "runtimeValue" + runtimeSuffix;
        EmitRuntimeConverterRead(builder, typeSymbol, typeName, runtimeConverterName, runtimeValueName, innerIndent, assignmentExpression =>
        {
            builder.Append(innerIndent).Append("    ").Append(valueVarName).Append(" = ").Append(assignmentExpression).AppendLine(";");
        });
        builder.Append(innerIndent).AppendLine("else");
        builder.Append(innerIndent).AppendLine("{");
        var bodyIndent = innerIndent + "    ";
        if (TryEmitReadWithStaticOptionsConverter(builder, sourceGenerationOptions, typeSymbol, bodyIndent, convertedValue =>
        {
            builder.Append(bodyIndent).Append(valueVarName).Append(" = ").Append(convertedValue).AppendLine(";");
        }))
        {
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        if (IsYamlNodeType(typeSymbol))
        {
            EmitReadWithYamlNodeConverter(builder, typeName, bodyIndent, valueExpression =>
            {
                builder.Append(bodyIndent).Append(valueVarName).Append(" = ").Append(valueExpression).AppendLine(";");
            });
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        if (IsUntypedObject(typeSymbol))
        {
            EmitReadWithUntypedObjectConverter(builder, bodyIndent, valueExpression =>
            {
                builder.Append(bodyIndent).Append(valueVarName).Append(" = ").Append(valueExpression).AppendLine(";");
            });
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        if (IsKnownScalar(typeSymbol))
        {
            var scalarType = typeSymbol;
            var acceptsNull = !typeSymbol.IsValueType;
            if (typeSymbol is INamedTypeSymbol nullableType && nullableType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            {
                scalarType = nullableType.TypeArguments[0];
                acceptsNull = true;
            }

            builder.Append(bodyIndent).AppendLine("if (reader.TokenType != global::SharpYaml.Serialization.YamlTokenType.Scalar)");
            builder.Append(bodyIndent).AppendLine("{");
            builder.Append(bodyIndent).AppendLine("    throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowExpectedScalar(reader);");
            builder.Append(bodyIndent).AppendLine("}");
            if (acceptsNull)
            {
                builder.Append(bodyIndent).AppendLine("if (global::SharpYaml.Serialization.YamlScalar.IsNull(reader))");
                builder.Append(bodyIndent).AppendLine("{");
                builder.Append(bodyIndent).AppendLine("    reader.Read();");
                builder.Append(bodyIndent).AppendLine("}");
                builder.Append(bodyIndent).AppendLine("else");
                builder.Append(bodyIndent).AppendLine("{");
                EmitReadScalarAssignment(builder, scalarType, valueVarName, indent: bodyIndent + "    ");
                builder.Append(bodyIndent).AppendLine("    reader.Read();");
                builder.Append(bodyIndent).AppendLine("}");
            }
            else
            {
                EmitReadScalarAssignment(builder, scalarType, valueVarName, indent: bodyIndent);
                builder.Append(bodyIndent).AppendLine("reader.Read();");
            }
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        if (indexByType.TryGetValue(typeSymbol, out var typeIndex))
        {
            builder.Append(bodyIndent).Append(valueVarName).Append(" = ReadValue").Append(typeIndex).AppendLine("(reader, runtimeConverters);");
            builder.Append(innerIndent).AppendLine("}");
            builder.Append(indent).AppendLine("}");
            return;
        }

        builder.Append(bodyIndent).AppendLine("throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowNotSupported(reader, \"The generated YAML serializer does not support this element type.\");");
        builder.Append(innerIndent).AppendLine("}");
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitWriteWithYamlNodeConverter(StringBuilder builder, string typeName, string valueExpression, string indent)
    {
        builder.Append(indent).Append("var yamlNodeConverter = writer.GetConverter(typeof(").Append(typeName).AppendLine("));");
        builder.Append(indent).Append("yamlNodeConverter.Write(writer, ").Append(valueExpression).AppendLine(");");
    }

    private static void EmitWriteWithUntypedObjectConverter(StringBuilder builder, string valueExpression, string indent)
    {
        builder.Append(indent).AppendLine("var objectConverter = writer.GetConverter(typeof(global::System.Object));");
        builder.Append(indent).Append("objectConverter.Write(writer, ").Append(valueExpression).AppendLine(");");
    }

    private static void EmitReadWithYamlNodeConverter(StringBuilder builder, string typeName, string indent, Action<string> emitAssignment)
    {
        builder.Append(indent).Append("var yamlNodeConverter = reader.GetConverter(typeof(").Append(typeName).AppendLine("));");
        builder.Append(indent).Append("var yamlNodeValue = yamlNodeConverter.Read(reader, typeof(").Append(typeName).AppendLine("));");
        builder.Append(indent).AppendLine("if (yamlNodeValue is null)");
        builder.Append(indent).AppendLine("{");
        emitAssignment("default");
        builder.Append(indent).AppendLine("}");
        builder.Append(indent).AppendLine("else");
        builder.Append(indent).AppendLine("{");
        emitAssignment("(" + typeName + ")yamlNodeValue");
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitReadWithUntypedObjectConverter(StringBuilder builder, string indent, Action<string> emitAssignment)
    {
        builder.Append(indent).AppendLine("var objectConverter = reader.GetConverter(typeof(global::System.Object));");
        builder.Append(indent).AppendLine("var objectValue = objectConverter.Read(reader, typeof(global::System.Object));");
        emitAssignment("objectValue");
    }

    private static bool IsBigInteger(ITypeSymbol type) => type is INamedTypeSymbol { Name: "BigInteger" } named
        && named.ContainingNamespace.ToDisplayString() == "System.Numerics";

    private static bool IsKnownScalar(ITypeSymbol type)
    {
        if (IsBigInteger(type)) return true;
        if (type is INamedTypeSymbol nullableType && nullableType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            return IsKnownScalar(nullableType.TypeArguments[0]);
        }

        if (type is INamedTypeSymbol named && named.TypeKind == TypeKind.Enum)
        {
            return true;
        }

        if (type is INamedTypeSymbol systemType &&
            string.Equals(systemType.ContainingNamespace?.ToDisplayString(), "System", StringComparison.Ordinal))
        {
             // Common non-primitive scalars supported out of the box (mirrors STJ built-ins).
             if (string.Equals(systemType.Name, "DateTime", StringComparison.Ordinal) ||
                 string.Equals(systemType.Name, "DateTimeOffset", StringComparison.Ordinal) ||
                 string.Equals(systemType.Name, "Guid", StringComparison.Ordinal) ||
                 string.Equals(systemType.Name, "TimeSpan", StringComparison.Ordinal) ||
                 string.Equals(systemType.Name, "DateOnly", StringComparison.Ordinal) ||
                 string.Equals(systemType.Name, "TimeOnly", StringComparison.Ordinal) ||
                 string.Equals(systemType.Name, "Half", StringComparison.Ordinal) ||
                 string.Equals(systemType.Name, "Int128", StringComparison.Ordinal) ||
                 string.Equals(systemType.Name, "UInt128", StringComparison.Ordinal))
             {
                 return true;
             }
         }

        return type.SpecialType is SpecialType.System_String
            or SpecialType.System_Boolean
            or SpecialType.System_Byte
            or SpecialType.System_SByte
            or SpecialType.System_Int16
            or SpecialType.System_UInt16
            or SpecialType.System_Int32
            or SpecialType.System_UInt32
            or SpecialType.System_Int64
            or SpecialType.System_UInt64
            or SpecialType.System_IntPtr
            or SpecialType.System_UIntPtr
            or SpecialType.System_Single
            or SpecialType.System_Double
            or SpecialType.System_Decimal
            or SpecialType.System_Char;
    }

    private static bool ImplementsAnyYamlLifecycleCallback(INamedTypeSymbol type)
    {
        foreach (var iface in type.AllInterfaces)
        {
            var name = iface.ToDisplayString();
            if (string.Equals(name, "SharpYaml.Serialization.IYamlOnDeserializing", StringComparison.Ordinal) ||
                string.Equals(name, "SharpYaml.Serialization.IYamlOnDeserialized", StringComparison.Ordinal) ||
                string.Equals(name, "SharpYaml.Serialization.IYamlOnSerializing", StringComparison.Ordinal) ||
                string.Equals(name, "SharpYaml.Serialization.IYamlOnSerialized", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TrySelectDeserializationConstructor(INamedTypeSymbol type, out IMethodSymbol? selectedConstructor, out string? notSupportedMessage)
    {
        selectedConstructor = null;
        notSupportedMessage = null;

        IMethodSymbol? attributed = null;
        foreach (var ctor in type.InstanceConstructors)
        {
            if (HasAttribute(ctor, "SharpYaml.Serialization.YamlConstructorAttribute") ||
                HasAttribute(ctor, "System.Text.Json.Serialization.JsonConstructorAttribute"))
            {
                if (attributed is not null)
                {
                    notSupportedMessage = $"Type '{type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}' defines multiple constructors annotated with [YamlConstructor] or [JsonConstructor].";
                    return false;
                }

                attributed = ctor;
            }
        }

        if (attributed is not null)
        {
            selectedConstructor = attributed;
            return true;
        }

        foreach (var ctor in type.InstanceConstructors)
        {
            if (ctor.DeclaredAccessibility == Accessibility.Public && ctor.Parameters.Length == 0)
            {
                selectedConstructor = ctor;
                return true;
            }
        }

        var publicCtors = type.InstanceConstructors.Where(static ctor => ctor.DeclaredAccessibility == Accessibility.Public).ToArray();
        if (publicCtors.Length == 1)
        {
            selectedConstructor = publicCtors[0];
            return true;
        }

        if (publicCtors.Length == 0)
        {
            notSupportedMessage = $"Type '{type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}' does not have a public constructor. Use [YamlConstructor] or [JsonConstructor] to opt into a non-public constructor.";
            return false;
        }

        notSupportedMessage = $"Type '{type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}' defines multiple public constructors. Use [YamlConstructor] or [JsonConstructor] to select the constructor to use for deserialization.";
        return false;
    }

    private static bool IsConstructorAccessibleFromGeneratedContext(IMethodSymbol constructor)
        => constructor.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal;

    private static string GetOptionalParameterDefaultValueExpression(IParameterSymbol parameter)
    {
        if (!parameter.HasExplicitDefaultValue)
        {
            throw new InvalidOperationException("Parameter does not define an explicit default value.");
        }

        var value = parameter.ExplicitDefaultValue;
        if (value is null)
        {
            return "default";
        }

        if (value is string str)
        {
            return ToLiteral(str);
        }

        if (value is bool boolean)
        {
            return boolean ? "true" : "false";
        }

        if (value is char ch)
        {
            return "'" + (ch == '\'' ? "\\'" : ch.ToString()) + "'";
        }

        if (parameter.Type is INamedTypeSymbol enumType && enumType.TypeKind == TypeKind.Enum)
        {
            var enumTypeName = enumType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var numeric = Convert.ToInt64(value);
            return $"({enumTypeName}){numeric}";
        }

        // Numeric primitives and other literals.
        return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "default";
    }

    private sealed class MemberReaderRegistry
    {
        private readonly Dictionary<string, int> _indexByKey = new(StringComparer.Ordinal);
        private readonly List<(string TypeName, string Body)> _readers = new();

        public int GetOrAdd(string typeName, string? attributeConverterTypeName, Func<string> createBody)
        {
            var key = typeName + "|" + attributeConverterTypeName;
            if (_indexByKey.TryGetValue(key, out var index))
            {
                return index;
            }

            index = _readers.Count;
            _indexByKey.Add(key, index);
            _readers.Add((typeName, string.Empty));
            _readers[index] = (typeName, createBody());
            return index;
        }

        public void Emit(StringBuilder builder)
        {
            for (var index = 0; index < _readers.Count; index++)
            {
                var (typeName, body) = _readers[index];
                builder.Append("    private static ").Append(typeName).Append(" ReadMemberValue").Append(index.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .AppendLine("(global::SharpYaml.Serialization.YamlReader reader, RuntimeCustomConverterCache runtimeConverters)");
                builder.AppendLine("    {");
                if (body.Contains("options."))
                {
                    builder.AppendLine("        var options = reader.Options;");
                }

                // No initializer: the compiler's definite assignment check then proves that every path of the body assigns the value,
                // so a shared reader can never overwrite a member with a default the inlined reader would not have assigned.
                builder.Append("        ").Append(typeName).AppendLine(" __memberValue;");
                builder.Append(body);
                builder.AppendLine("        return __memberValue;");
                builder.AppendLine("    }");
                builder.AppendLine();
            }
        }
    }

    private sealed class MemberModel
    {
        public MemberModel(
            ISymbol symbol,
            ITypeSymbol type,
            string serializedNameExpressionForRead,
            string serializedNameExpressionForWrite,
            string accessExpression,
            Func<string, string> assignExpression,
            int? ignoreCondition,
            string? attributeConverterTypeName,
            string? objectCreationHandling,
            string? blockSequenceMappingStyle,
            string? blockSequenceSequenceStyle,
            bool isRequired,
            bool isIgnoredOnRead,
            bool isInitOnly,
            bool isRequiredKeyword)
        {
            Symbol = symbol;
            Type = type;
            SerializedNameExpressionForRead = serializedNameExpressionForRead;
            SerializedNameExpressionForWrite = serializedNameExpressionForWrite;
            AccessExpression = accessExpression;
            AssignExpression = assignExpression;
            IgnoreCondition = ignoreCondition;
            AttributeConverterTypeName = attributeConverterTypeName;
            ObjectCreationHandling = objectCreationHandling;
            BlockSequenceMappingStyle = blockSequenceMappingStyle;
            BlockSequenceSequenceStyle = blockSequenceSequenceStyle;
            IsRequired = isRequired;
            IsIgnoredOnRead = isIgnoredOnRead;
            IsInitOnly = isInitOnly;
            IsRequiredKeyword = isRequiredKeyword;
        }

        public ISymbol Symbol { get; }
        public ITypeSymbol Type { get; }
        public string SerializedNameExpressionForRead { get; }
        public string SerializedNameExpressionForWrite { get; }
        public string AccessExpression { get; }
        public Func<string, string> AssignExpression { get; }
        public int? IgnoreCondition { get; }
        public string? AttributeConverterTypeName { get; }
        public string? ObjectCreationHandling { get; }
        public string? BlockSequenceMappingStyle { get; }
        public string? BlockSequenceSequenceStyle { get; }
        public bool IsRequired { get; }
        public bool IsIgnoredOnRead { get; }
        public bool IsInitOnly { get; }
        public bool IsRequiredKeyword { get; }

        public MemberModel WithAssignExpression(Func<string, string> assignExpression) => new(
            Symbol,
            Type,
            SerializedNameExpressionForRead,
            SerializedNameExpressionForWrite,
            AccessExpression,
            assignExpression,
            IgnoreCondition,
            AttributeConverterTypeName,
            ObjectCreationHandling,
            BlockSequenceMappingStyle,
            BlockSequenceSequenceStyle,
            IsRequired,
            IsIgnoredOnRead,
            IsInitOnly,
            IsRequiredKeyword);
        public bool NeedsObjectInitializer => IsInitOnly || IsRequiredKeyword;
    }

    private enum ExtensionDataKind
    {
        Dictionary,
        Mapping,
    }

    private sealed class ExtensionDataMemberModel
    {
        public ExtensionDataMemberModel(
            ISymbol symbol,
            ITypeSymbol type,
            ExtensionDataKind kind,
            ITypeSymbol? dictionaryValueType,
            string accessExpression,
            Func<string, string>? assignExpression,
            bool canAssign,
            bool isInitOnly)
        {
            Symbol = symbol;
            Type = type;
            Kind = kind;
            DictionaryValueType = dictionaryValueType;
            AccessExpression = accessExpression;
            AssignExpression = assignExpression;
            CanAssign = canAssign;
            IsInitOnly = isInitOnly;
        }

        public ISymbol Symbol { get; }
        public ITypeSymbol Type { get; }
        public ExtensionDataKind Kind { get; }
        public ITypeSymbol? DictionaryValueType { get; }
        public string AccessExpression { get; }
        public Func<string, string>? AssignExpression { get; }
        public bool CanAssign { get; }
        public bool IsInitOnly { get; }
    }

    private static MemberModel CreateMemberModel(ISymbol member, JsonNamingPolicy? propertyNamingPolicy)
    {
        var (nameForRead, nameForWrite) = GetSerializedMemberNameExpressions(member, propertyNamingPolicy);
        var type = GetMemberType(member) ?? throw new InvalidOperationException("Member type could not be determined.");
        var accessExpression = member is IPropertySymbol prop ? "value." + prop.Name : "value." + member.Name;
        Func<string, string> assign = member is IPropertySymbol propAssign
            ? rhs => "instance." + propAssign.Name + " = " + rhs
            : rhs => "instance." + member.Name + " = " + rhs;
        var ignoreCondition = TryGetIgnoreCondition(member, out var condition) ? condition : (int?)null;
        var converterTypeName = GetYamlConverterAttributeTypeName(member);
        var objectCreationHandling = GetObjectCreationHandling(member);
        var (blockSequenceMappingStyle, blockSequenceSequenceStyle) = GetBlockSequenceItemStyles(member);
        var isRequiredKeyword = member is IPropertySymbol { IsRequired: true } || member is IFieldSymbol { IsRequired: true };
        var isRequired = isRequiredKeyword || HasAttribute(member, "SharpYaml.Serialization.YamlRequiredAttribute") || HasAttribute(member, "System.Text.Json.Serialization.JsonRequiredAttribute");
        var isIgnoredOnRead = ignoreCondition == IgnoreWhenReading;
        var isInitOnly = member is IPropertySymbol property && IsInitOnlyProperty(property);
        return new MemberModel(member, type, nameForRead, nameForWrite, accessExpression, assign, ignoreCondition, converterTypeName, objectCreationHandling, blockSequenceMappingStyle, blockSequenceSequenceStyle, isRequired, isIgnoredOnRead, isInitOnly, isRequiredKeyword);
    }

    private static (string ForRead, string ForWrite) GetSerializedMemberNameExpressions(ISymbol member, JsonNamingPolicy? propertyNamingPolicy)
    {
        foreach (var attribute in member.GetAttributes())
        {
            if (attribute.AttributeClass is null)
            {
                continue;
            }

            if (string.Equals(attribute.AttributeClass.ToDisplayString(), "SharpYaml.Serialization.YamlPropertyNameAttribute", StringComparison.Ordinal))
            {
                if (attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is string yamlName)
                {
                    var nameLiteral = ToLiteral(yamlName);
                    return (nameLiteral, nameLiteral);
                }
            }
        }

        foreach (var attribute in member.GetAttributes())
        {
            if (attribute.AttributeClass is null)
            {
                continue;
            }

            if (string.Equals(attribute.AttributeClass.ToDisplayString(), "System.Text.Json.Serialization.JsonPropertyNameAttribute", StringComparison.Ordinal))
            {
                if (attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is string jsonName)
                {
                    var nameLiteral = ToLiteral(jsonName);
                    return (nameLiteral, nameLiteral);
                }
            }
        }

        var name = ApplyNamingPolicy(member.Name, propertyNamingPolicy);
        var resolvedLiteral = ToLiteral(name);
        return (resolvedLiteral, resolvedLiteral);
    }

    private static string ApplyNamingPolicy(string name, JsonNamingPolicy? policy)
    {
        if (policy is null || string.IsNullOrEmpty(name))
        {
            return name;
        }

        return policy.ConvertName(name);
    }

    private static JsonNamingPolicy? ResolveJsonNamingPolicy(string? policyName)
    {
        if (string.IsNullOrEmpty(policyName) || string.Equals(policyName, "Unspecified", StringComparison.Ordinal))
        {
            return null;
        }

        var property = typeof(JsonNamingPolicy).GetProperty(policyName, BindingFlags.Public | BindingFlags.Static);
        if (property is null)
        {
            return null;
        }

        return property.GetValue(null) as JsonNamingPolicy;
    }

    private const int IgnoreNever = 0;
    private const int IgnoreWhenWritingNull = 1;
    private const int IgnoreWhenWritingDefault = 2;
    private const int IgnoreAlways = 3;
    private const int IgnoreWhenWriting = 4;
    private const int IgnoreWhenReading = 5;

    private const int DiscriminatorStyleTag = 0;
    private const int DiscriminatorStyleProperty = 1;
    private const int DiscriminatorStyleBoth = 2;
    private const int UnknownDerivedTypeHandlingFail = 0;
    private const int UnknownDerivedTypeHandlingFallBackToBase = 1;

    private static int? GetDefaultIgnoreCondition(SourceGenerationOptionsModel options)
        => options.DefaultIgnoreCondition switch
        {
            "Never" => IgnoreNever,
            "WhenWritingNull" => IgnoreWhenWritingNull,
            "WhenWritingDefault" => IgnoreWhenWritingDefault,
            "Always" => IgnoreAlways,
            "WhenWriting" => IgnoreWhenWriting,
            "WhenReading" => IgnoreWhenReading,
            _ => null,
        };

    private static int? GetDiscriminatorStyle(SourceGenerationOptionsModel options)
        => options.DiscriminatorStyle switch
        {
            "Tag" => DiscriminatorStyleTag,
            "Property" => DiscriminatorStyleProperty,
            "Both" => DiscriminatorStyleBoth,
            _ => null,
        };

    private static int? GetUnknownDerivedTypeHandling(SourceGenerationOptionsModel options)
        => options.UnknownDerivedTypeHandling switch
        {
            "Fail" => UnknownDerivedTypeHandlingFail,
            "FallBackToBase" => UnknownDerivedTypeHandlingFallBackToBase,
            _ => null,
        };

    private static string? GetUnmappedMemberHandling(SourceGenerationOptionsModel options)
        => options.UnmappedMemberHandling is { Length: > 0 } value ? value : null;

    private static string? GetPreferredObjectCreationHandling(SourceGenerationOptionsModel options)
        => options.PreferredObjectCreationHandling is { Length: > 0 } value ? value : null;

    private static string? GetDuplicateKeyHandling(SourceGenerationOptionsModel options)
        => options.DuplicateKeyHandling is { Length: > 0 } value ? value : null;

    private static bool? GetSortedMappingOrder(SourceGenerationOptionsModel options)
        => options.MappingOrder switch
        {
            "Sorted" => true,
            "Declaration" => false,
            _ => null,
        };

    private static string GetPropertyNameComparerExpression(SourceGenerationOptionsModel options)
        => options.PropertyNameCaseInsensitive switch
        {
            true => "global::System.StringComparer.OrdinalIgnoreCase",
            false => "global::System.StringComparer.Ordinal",
            _ => "options.PropertyNameCaseInsensitive ? global::System.StringComparer.OrdinalIgnoreCase : global::System.StringComparer.Ordinal",
        };

    private static string GetPropertyNameComparisonExpression(SourceGenerationOptionsModel options)
        => options.PropertyNameCaseInsensitive switch
        {
            true => "global::System.StringComparison.OrdinalIgnoreCase",
            false => "global::System.StringComparison.Ordinal",
            _ => "options.PropertyNameCaseInsensitive ? global::System.StringComparison.OrdinalIgnoreCase : global::System.StringComparison.Ordinal",
        };

    private static string GetMergeEnabledExpression(SourceGenerationOptionsModel options)
        => options.Schema switch
        {
            "Core" or "Extended" => "true",
            "Failsafe" or "Json" => "false",
            _ => "options.Schema is global::SharpYaml.YamlSchemaKind.Core or global::SharpYaml.YamlSchemaKind.Extended",
        };

    private static string GetDiscriminatorPropertyNameExpression(PolymorphismInfoModel polymorphism, SourceGenerationOptionsModel options)
    {
        if (polymorphism.DiscriminatorPropertyNameOverride is not null)
        {
            return ToLiteral(polymorphism.DiscriminatorPropertyNameOverride);
        }

        if (options.TypeDiscriminatorPropertyName is not null)
        {
            return ToLiteral(options.TypeDiscriminatorPropertyName);
        }

        return "options.PolymorphismOptions.TypeDiscriminatorPropertyName";
    }

    private static bool DiscriminatorStyleWritesTag(int style)
        => style is DiscriminatorStyleTag or DiscriminatorStyleBoth;

    private static bool DiscriminatorStyleWritesProperty(int style)
        => style is DiscriminatorStyleProperty or DiscriminatorStyleBoth;

    private static bool DiscriminatorStyleReadsTag(int style)
        => style is DiscriminatorStyleTag or DiscriminatorStyleBoth;

    private static bool DiscriminatorStyleReadsProperty(int style)
        => style is DiscriminatorStyleProperty or DiscriminatorStyleBoth;

    /// <summary>
    /// Emits dictionary key tracking according to duplicate handling, independently of merge-key support.
    /// </summary>
    private static void EmitDictionarySeenKeys(StringBuilder builder, string? duplicateKeyHandling, string comparerExpression, string variableName, string indent, string keyTypeName = "string", string? dictionaryExpression = null)
    {
        if (string.Equals(duplicateKeyHandling, "LastWins", StringComparison.Ordinal))
        {
            return;
        }

        builder.Append(indent).Append("global::System.Collections.Generic.ISet<").Append(keyTypeName).Append(">? ").Append(variableName).Append(" = ");
        if (duplicateKeyHandling is null)
        {
            builder.Append("options.DuplicateKeyHandling == global::SharpYaml.YamlDuplicateKeyHandling.LastWins ? null : ");
        }
        if (dictionaryExpression is null)
        {
            builder.Append("new global::System.Collections.Generic.HashSet<string>(").Append(comparerExpression).AppendLine(");");
        }
        else
        {
            builder.Append("CreateDictionaryKeySet(").Append(dictionaryExpression).AppendLine(");");
            builder.Append(indent).Append("var ").Append(variableName).Append("UseDictionary = ");
            if (duplicateKeyHandling is null)
            {
                builder.Append("options.DuplicateKeyHandling != global::SharpYaml.YamlDuplicateKeyHandling.LastWins && ");
            }
            builder.Append(variableName).AppendLine(" is null;");
            builder.Append(indent).Append("if (").Append(variableName).Append("UseDictionary) { ").Append(variableName)
                .Append(" = new global::System.Collections.Generic.HashSet<").Append(keyTypeName).AppendLine(">(); }");
        }
    }

    /// <summary>
    /// Emits the handling of a duplicate dictionary key inside a generated dictionary loop, before the value of the
    /// duplicate is read, mirroring <c>YamlDictionaryConverterHelper</c>: <c>Error</c> throws at the value,
    /// <c>FirstWins</c> skips the value and continues with the next entry, and <c>LastWins</c> lets the value be read
    /// and replace the first. The caller emits no check at all when the handling is <c>LastWins</c> at build time.
    /// </summary>
    private static void EmitDuplicateKeyHandling(StringBuilder builder, string? duplicateKeyHandling, string duplicateKeyExpression, string indent)
    {
        switch (duplicateKeyHandling)
        {
            case "Error":
                builder.Append(indent).Append("throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowDuplicateMappingKey(reader, ").Append(duplicateKeyExpression).AppendLine(");");
                return;
            case "FirstWins":
                builder.Append(indent).AppendLine("reader.Skip();");
                builder.Append(indent).AppendLine("continue;");
                return;
            case "LastWins":
                return;
        }

        builder.Append(indent).AppendLine("switch (options.DuplicateKeyHandling)");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).AppendLine("    case global::SharpYaml.YamlDuplicateKeyHandling.Error:");
        builder.Append(indent).Append("        throw global::SharpYaml.Serialization.YamlThrowHelper.ThrowDuplicateMappingKey(reader, ").Append(duplicateKeyExpression).AppendLine(");");
        builder.Append(indent).AppendLine("    case global::SharpYaml.YamlDuplicateKeyHandling.FirstWins:");
        builder.Append(indent).AppendLine("        reader.Skip();");
        builder.Append(indent).AppendLine("        continue;");
        builder.Append(indent).AppendLine("}");
    }

    /// <summary>
    /// Emits the duplicate detection of a member or constructor parameter key inside a generated <c>ReadMember</c>, mirroring
    /// <c>YamlObjectConverter</c>: only explicit keys count, so a key reached through a merge key (<c>&lt;&lt;</c>) is never a duplicate.
    /// Under <c>FirstWins</c> the value of a duplicate is skipped and <c>ReadMember</c> returns.
    /// </summary>
    /// <summary>
    /// Emits the declaration of <c>explicitKeys</c>, the set of the explicit keys of the mapping being read, which a
    /// merged mapping must not override. Most mappings have no merge key, so the set is only created when one is read,
    /// from the flags of the members that explicit keys matched, or when a second explicit key matches no member,
    /// which no flag records: the first one, most often the discriminator of a polymorphic value, is kept in
    /// <c>unmatchedKey</c>.
    /// </summary>
    /// <param name="builder">The builder of the generated source.</param>
    /// <param name="seenMembers">The flag variable and the serialized name expression of each member.</param>
    /// <param name="comparerExpression">The expression of the comparer of property names.</param>
    private static void EmitExplicitKeysDeclaration(StringBuilder builder, List<KeyValuePair<string, string>> seenMembers, string comparerExpression)
    {
        builder.AppendLine("        global::System.Collections.Generic.HashSet<string>? explicitKeys = null;");
        builder.AppendLine("        string? unmatchedKey = null;");
        builder.AppendLine("        global::System.Collections.Generic.HashSet<string> CreateExplicitKeys()");
        builder.AppendLine("        {");
        builder.Append("            var keys = new global::System.Collections.Generic.HashSet<string>(").Append(comparerExpression).AppendLine(");");
        builder.AppendLine("            if (unmatchedKey is not null) { keys.Add(unmatchedKey); }");
        foreach (var seenMember in seenMembers)
        {
            builder.Append("            if (").Append(seenMember.Key).Append(") { keys.Add(").Append(seenMember.Value).AppendLine("); }");
        }

        builder.AppendLine("            return keys;");
        builder.AppendLine("        }");
    }

    /// <summary>Emits, in the branch of <c>ReadMember</c> for a key that matches no member, the recording of an explicit key.</summary>
    private static void EmitUnmatchedExplicitKey(StringBuilder builder)
    {
        builder.AppendLine("                if (isExplicitKey && mergeEnabled && explicitKeys is null)");
        builder.AppendLine("                {");
        builder.AppendLine("                    if (unmatchedKey is null)");
        builder.AppendLine("                    {");
        builder.AppendLine("                        unmatchedKey = key;");
        builder.AppendLine("                    }");
        builder.AppendLine("                    else");
        builder.AppendLine("                    {");
        builder.AppendLine("                        explicitKeys = CreateExplicitKeys();");
        builder.AppendLine("                        explicitKeys.Add(key);");
        builder.AppendLine("                    }");
        builder.AppendLine("                }");
    }

    private static void EmitMemberDuplicateKeyCheck(StringBuilder builder, string? duplicateKeyHandling, string seenVarName, string indent)
    {
        if (string.Equals(duplicateKeyHandling, "LastWins", StringComparison.Ordinal))
        {
            // No duplicate to detect, but the flag still tells the explicit keys.
            builder.Append(indent).Append("if (isExplicitKey) { ").Append(seenVarName).AppendLine(" = true; }");
            return;
        }

        const string throwStatement = "throw new global::SharpYaml.YamlException(reader.SourceName, keyStart, keyEnd, $\"Duplicate mapping key '{key}'.\");";
        builder.Append(indent).AppendLine("if (isExplicitKey)");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).Append("    if (").Append(seenVarName).AppendLine(")");
        builder.Append(indent).AppendLine("    {");
        switch (duplicateKeyHandling)
        {
            case "Error":
                builder.Append(indent).Append("        ").AppendLine(throwStatement);
                break;
            case "FirstWins":
                builder.Append(indent).AppendLine("        reader.Skip();");
                builder.Append(indent).AppendLine("        return;");
                break;
            default:
                builder.Append(indent).AppendLine("        if (options.DuplicateKeyHandling == global::SharpYaml.YamlDuplicateKeyHandling.Error)");
                builder.Append(indent).AppendLine("        {");
                builder.Append(indent).Append("            ").AppendLine(throwStatement);
                builder.Append(indent).AppendLine("        }");
                builder.Append(indent).AppendLine("        if (options.DuplicateKeyHandling == global::SharpYaml.YamlDuplicateKeyHandling.FirstWins)");
                builder.Append(indent).AppendLine("        {");
                builder.Append(indent).AppendLine("            reader.Skip();");
                builder.Append(indent).AppendLine("            return;");
                builder.Append(indent).AppendLine("        }");
                break;
        }

        builder.Append(indent).AppendLine("    }");
        builder.Append(indent).Append("    ").Append(seenVarName).AppendLine(" = true;");
        builder.Append(indent).AppendLine("}");
    }

    private static void EmitUnknownDerivedTypeFailure(
        StringBuilder builder,
        int? unknownDerivedTypeHandling,
        string throwExpression,
        string indent)
    {
        if (unknownDerivedTypeHandling.HasValue)
        {
            if (unknownDerivedTypeHandling.Value == UnknownDerivedTypeHandlingFail)
            {
                builder.Append(indent).Append("throw ").Append(throwExpression).AppendLine(";");
            }

            return;
        }

        builder.Append(indent).AppendLine("if (unknownDerivedTypeHandling == global::SharpYaml.YamlUnknownDerivedTypeHandling.Fail)");
        builder.Append(indent).AppendLine("{");
        builder.Append(indent).Append("    throw ").Append(throwExpression).AppendLine(";");
        builder.Append(indent).AppendLine("}");
    }

    private static string? GetYamlConverterAttributeTypeName(ISymbol member)
    {
        foreach (var attribute in member.GetAttributes())
        {
            if (attribute.AttributeClass is null)
            {
                continue;
            }

            if (!string.Equals(attribute.AttributeClass.ToDisplayString(), "SharpYaml.Serialization.YamlConverterAttribute", StringComparison.Ordinal))
            {
                continue;
            }

            if (attribute.ConstructorArguments.Length != 1)
            {
                continue;
            }

            var argument = attribute.ConstructorArguments[0];
            if (argument.Kind != TypedConstantKind.Type || argument.Value is not ITypeSymbol converterType)
            {
                continue;
            }

            return converterType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        }

        return null;
    }

    private static bool TryGetStaticOptionsConverterType(SourceGenerationOptionsModel options, ITypeSymbol type, out ITypeSymbol converterType, out int converterIndex)
    {
        if (!options.ConverterTypes.IsDefaultOrEmpty)
        {
            for (var i = 0; i < options.ConverterTypes.Length; i++)
            {
                var candidate = options.ConverterTypes[i];
                for (var current = candidate as INamedTypeSymbol; current is not null; current = current.BaseType)
                {
                    if (current.IsGenericType &&
                        current.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::SharpYaml.Serialization.YamlConverter<T>" &&
                        current.TypeArguments.Length == 1 &&
                        SymbolEqualityComparer.Default.Equals(current.TypeArguments[0], type))
                    {
                        converterType = candidate;
                        converterIndex = i;
                        return true;
                    }
                }
            }
        }

        converterType = null!;
        converterIndex = -1;
        return false;
    }

    /// <summary>
    /// Checks whether the given type is handled by a converter — either via a [YamlConverter] attribute
    /// on the type itself, or via a context-level YamlConverter&lt;T&gt; registration.
    /// Nullable&lt;T&gt; value types are unwrapped before checking.
    /// </summary>
    private static bool IsTypeHandledByConverter(
        ITypeSymbol typeToCheck,
        ImmutableArray<ITypeSymbol> converterTypes,
        Compilation compilation)
    {
        // Unwrap Nullable<T> for value types.
        var unwrappedType = typeToCheck;
        if (typeToCheck is INamedTypeSymbol nullable && nullable.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            unwrappedType = nullable.TypeArguments[0];
        }

        // Check if the type itself has [YamlConverter(typeof(...))].
        if (GetYamlConverterAttributeTypeName(unwrappedType) is not null)
        {
            return true;
        }

        // Check if a context-level converter handles this type.
        if (!converterTypes.IsDefaultOrEmpty)
        {
            var yamlConverterOfT = compilation.GetTypeByMetadataName("SharpYaml.Serialization.YamlConverter`1");
            if (yamlConverterOfT is not null)
            {
                foreach (var converterType in converterTypes)
                {
                    // Walk up the base type chain looking for YamlConverter<T>.
                    for (var current = converterType as INamedTypeSymbol; current is not null; current = current.BaseType)
                    {
                        if (current.IsGenericType &&
                            SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, yamlConverterOfT) &&
                            current.TypeArguments.Length == 1 &&
                            SymbolEqualityComparer.Default.Equals(current.TypeArguments[0], unwrappedType))
                        {
                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }

    private static bool IsUntypedObject(ITypeSymbol type)
        => type.SpecialType == SpecialType.System_Object;

    private static ImmutableArray<ISymbol> GetSerializableMembers(INamedTypeSymbol type)
    {
        // Arrays/collections/dictionaries are handled by dedicated generated code paths, not as object graphs.
        if (TryGetArrayElementType(type, out _) ||
            TryGetSequenceElementType(type, out _, out _) ||
            TryGetDictionaryTypes(type, out _, out _, out _))
        {
            return ImmutableArray<ISymbol>.Empty;
        }

        // Include base members for parity with reflection/STJ behavior, but prefer the most-derived
        // member when a derived type hides/overrides a base member with the same CLR name.
        var members = new List<ISymbol>();
        var indexByClrName = new Dictionary<string, int>(StringComparer.Ordinal);

        var hierarchy = new Stack<INamedTypeSymbol>();
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (current.SpecialType == SpecialType.System_Object)
            {
                break;
            }

            hierarchy.Push(current);
        }

        while (hierarchy.Count != 0)
        {
            var current = hierarchy.Pop();
            foreach (var member in current.GetMembers())
            {
                if (member is IPropertySymbol property)
                {
                    if (property.IsIndexer)
                    {
                        continue;
                    }

                    var hasIncludeAttr = HasAttribute(property, "SharpYaml.Serialization.YamlIncludeAttribute") || HasAttribute(property, "System.Text.Json.Serialization.JsonIncludeAttribute");
                    var canRead = property.GetMethod is { DeclaredAccessibility: Accessibility.Public } || hasIncludeAttr;
                    if (!canRead)
                    {
                        continue;
                    }

                    if (IsIgnoredAlways(property))
                    {
                        continue;
                    }

                    if (indexByClrName.TryGetValue(property.Name, out var existingIndex))
                    {
                        members[existingIndex] = property;
                    }
                    else
                    {
                        indexByClrName.Add(property.Name, members.Count);
                        members.Add(property);
                    }

                    continue;
                }

                if (member is IFieldSymbol field)
                {
                    if (!HasAttribute(field, "SharpYaml.Serialization.YamlIncludeAttribute") && !HasAttribute(field, "System.Text.Json.Serialization.JsonIncludeAttribute"))
                    {
                        continue;
                    }

                    if (IsIgnoredAlways(field))
                    {
                        continue;
                    }

                    if (indexByClrName.TryGetValue(field.Name, out var existingIndex))
                    {
                        members[existingIndex] = field;
                    }
                    else
                    {
                        indexByClrName.Add(field.Name, members.Count);
                        members.Add(field);
                    }
                }
            }
        }

        return members.ToImmutableArray();
    }

    private static ImmutableArray<ISymbol> GetExtensionDataMembers(INamedTypeSymbol type)
    {
        var matches = ImmutableArray.CreateBuilder<ISymbol>();

        var hierarchy = new Stack<INamedTypeSymbol>();
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (current.SpecialType == SpecialType.System_Object)
            {
                break;
            }

            hierarchy.Push(current);
        }

        while (hierarchy.Count != 0)
        {
            var current = hierarchy.Pop();
            foreach (var member in current.GetMembers())
            {
                if (member is not IPropertySymbol && member is not IFieldSymbol)
                {
                    continue;
                }

                if (HasAttribute(member, "SharpYaml.Serialization.YamlExtensionDataAttribute") ||
                    HasAttribute(member, "System.Text.Json.Serialization.JsonExtensionDataAttribute"))
                {
                    matches.Add(member);
                }
            }
        }

        return matches.ToImmutable();
    }

    private static bool IsSupportedExtensionDataMemberType(ITypeSymbol type)
    {
        if (string.Equals(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), "global::SharpYaml.Model.YamlMapping", StringComparison.Ordinal))
        {
            return true;
        }

        if (TryGetDictionaryValueType(type, out var valueType))
        {
            if (valueType.SpecialType == SpecialType.System_Object)
            {
                return true;
            }

            if (IsYamlNodeType(valueType))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsYamlNodeType(ITypeSymbol type)
    {
        for (var current = type; current is not null; current = (current as INamedTypeSymbol)?.BaseType)
        {
            if (string.Equals(current.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), "global::SharpYaml.Model.YamlNode", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static ExtensionDataMemberModel? TryCreateExtensionDataMemberModel(INamedTypeSymbol type)
    {
        var extensionDataMembers = GetExtensionDataMembers(type);
        if (extensionDataMembers.Length != 1)
        {
            return null;
        }

        var symbol = extensionDataMembers[0];
        var memberType = GetMemberType(symbol);
        if (memberType is null || !IsSupportedExtensionDataMemberType(memberType))
        {
            return null;
        }

        ExtensionDataKind kind;
        ITypeSymbol? dictionaryValueType = null;
        if (string.Equals(memberType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), "global::SharpYaml.Model.YamlMapping", StringComparison.Ordinal))
        {
            kind = ExtensionDataKind.Mapping;
        }
        else
        {
            kind = ExtensionDataKind.Dictionary;
            _ = TryGetDictionaryValueType(memberType, out dictionaryValueType);
        }

        var accessExpression = "instance." + symbol.Name;
        Func<string, string>? assignExpression = null;
        var canAssign = false;
        var isInitOnly = false;

        if (symbol is IPropertySymbol property)
        {
            isInitOnly = IsInitOnlyProperty(property);
            if (property.SetMethod is not null)
            {
                canAssign = !isInitOnly;
                if (canAssign)
                {
                    assignExpression = rhs => "instance." + property.Name + " = " + rhs;
                }
            }
        }
        else if (symbol is IFieldSymbol field)
        {
            canAssign = !field.IsConst && !field.IsReadOnly;
            if (canAssign)
            {
                assignExpression = rhs => "instance." + field.Name + " = " + rhs;
            }
        }

        return new ExtensionDataMemberModel(symbol, memberType, kind, dictionaryValueType, accessExpression, assignExpression, canAssign, isInitOnly);
    }

    private static bool IsWritableMember(ISymbol member)
    {
        if (member is IPropertySymbol property)
        {
            if (property.SetMethod is null)
            {
                return false;
            }

            var hasIncludeAttr = HasAttribute(property, "SharpYaml.Serialization.YamlIncludeAttribute") || HasAttribute(property, "System.Text.Json.Serialization.JsonIncludeAttribute");
            return property.SetMethod.DeclaredAccessibility == Accessibility.Public || hasIncludeAttr;
        }

        if (member is IFieldSymbol field)
        {
            if (field.IsConst || field.IsReadOnly)
            {
                return false;
            }

            return true;
        }

        return false;
    }

    private static bool IsInitOnlyProperty(IPropertySymbol property)
    {
        if (property.SetMethod is not { } setMethod)
        {
            return false;
        }

        foreach (var modifier in setMethod.ReturnTypeCustomModifiers)
        {
            if (!modifier.IsOptional &&
                string.Equals(modifier.Modifier.ToDisplayString(), "System.Runtime.CompilerServices.IsExternalInit", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static ITypeSymbol? GetMemberType(ISymbol member)
        => member switch
        {
            IPropertySymbol p => p.Type,
            IFieldSymbol f => f.Type,
            _ => null,
        };

    private static bool HasAttribute(ISymbol symbol, string metadataName)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            if (attribute.AttributeClass is null)
            {
                continue;
            }

            if (string.Equals(attribute.AttributeClass.ToDisplayString(), metadataName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsIgnoredAlways(ISymbol symbol)
        => TryGetIgnoreCondition(symbol, out var condition) && condition == IgnoreAlways;

    private static bool TryGetIgnoreCondition(ISymbol symbol, out int condition)
    {
        condition = IgnoreNever;

        foreach (var attribute in symbol.GetAttributes())
        {
            if (attribute.AttributeClass is null)
            {
                continue;
            }

            var attributeName = attribute.AttributeClass.ToDisplayString();
            var isYamlIgnore = string.Equals(attributeName, "SharpYaml.Serialization.YamlIgnoreAttribute", StringComparison.Ordinal);
            var isJsonIgnore = string.Equals(attributeName, "System.Text.Json.Serialization.JsonIgnoreAttribute", StringComparison.Ordinal);
            if (!isYamlIgnore && !isJsonIgnore)
            {
                continue;
            }

            condition = IgnoreAlways;

            foreach (var pair in attribute.NamedArguments)
            {
                if (!string.Equals(pair.Key, "Condition", StringComparison.Ordinal))
                {
                    continue;
                }

                if (pair.Value.Value is not null)
                {
                    var conditionValue = Convert.ToInt32(pair.Value.Value);
                    condition = isJsonIgnore ? MapJsonIgnoreConditionValue(conditionValue) : conditionValue;
                    break;
                }
            }

            return true;
        }

        return false;
    }

    private static int MapJsonIgnoreConditionValue(int condition)
        => condition switch
        {
            0 => IgnoreNever,
            1 => IgnoreAlways,
            2 => IgnoreWhenWritingDefault,
            3 => IgnoreWhenWritingNull,
            4 => IgnoreWhenWriting,
            5 => IgnoreWhenReading,
            _ => IgnoreNever,
        };

    private static bool DerivesFromYamlSerializerContext(INamedTypeSymbol symbol)
    {
        for (var current = symbol; current is not null; current = current.BaseType)
        {
            if (string.Equals(current.ToDisplayString(), "SharpYaml.Serialization.YamlSerializerContext", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryCreateSerializableTypeModel(AttributeData attribute, out SerializableTypeModel model)
    {
        model = null!;

        if (!IsYamlSerializableAttribute(attribute) && !IsJsonSerializableAttribute(attribute))
        {
            return false;
        }

        if (attribute.ConstructorArguments.Length != 1)
        {
            return false;
        }

        var argument = attribute.ConstructorArguments[0];
        if (argument.Kind != TypedConstantKind.Type || argument.Value is not ITypeSymbol typeSymbol)
        {
            return false;
        }

        model = new SerializableTypeModel(typeSymbol, GetTypeInfoPropertyNameOverride(attribute));
        return true;
    }

    private static bool TryCreateDerivedTypeMappingModel(AttributeData attribute, out DerivedTypeMappingModel model)
    {
        model = null!;

        if (!string.Equals(attribute.AttributeClass?.ToDisplayString(), "SharpYaml.Serialization.YamlDerivedTypeMappingAttribute", StringComparison.Ordinal))
        {
            return false;
        }

        if (attribute.ConstructorArguments.Length < 2 ||
            attribute.ConstructorArguments[0].Kind != TypedConstantKind.Type ||
            attribute.ConstructorArguments[0].Value is not ITypeSymbol baseType ||
            attribute.ConstructorArguments[1].Kind != TypedConstantKind.Type ||
            attribute.ConstructorArguments[1].Value is not ITypeSymbol derivedType)
        {
            return false;
        }

        string? discriminator = null;
        if (attribute.ConstructorArguments.Length >= 3)
        {
            discriminator = attribute.ConstructorArguments[2].Value switch
            {
                string s => s,
                int i => i.ToString(global::System.Globalization.CultureInfo.InvariantCulture),
                _ => null,
            };
        }

        string? tag = null;
        foreach (var pair in attribute.NamedArguments)
        {
            if (string.Equals(pair.Key, "Tag", StringComparison.Ordinal) && pair.Value.Value is string tagValue)
            {
                tag = tagValue;
            }
        }

        model = new DerivedTypeMappingModel(
            baseType,
            derivedType,
            discriminator,
            tag,
            attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation());
        return true;
    }

    private static bool IsYamlSerializableAttribute(AttributeData attribute)
        => string.Equals(attribute.AttributeClass?.ToDisplayString(), "SharpYaml.Serialization.YamlSerializableAttribute", StringComparison.Ordinal);

    private static bool IsJsonSerializableAttribute(AttributeData attribute)
        => string.Equals(attribute.AttributeClass?.ToDisplayString(), "System.Text.Json.Serialization.JsonSerializableAttribute", StringComparison.Ordinal);

    private static bool IsJsonSourceGenerationOptionsAttribute(AttributeData attribute)
        => string.Equals(attribute.AttributeClass?.ToDisplayString(), "System.Text.Json.Serialization.JsonSourceGenerationOptionsAttribute", StringComparison.Ordinal);

    private static bool IsYamlSourceGenerationOptionsAttribute(AttributeData attribute)
        => string.Equals(attribute.AttributeClass?.ToDisplayString(), "SharpYaml.Serialization.YamlSourceGenerationOptionsAttribute", StringComparison.Ordinal);

    private static ImmutableArray<DerivedTypeMappingModel> ValidateDerivedTypeMappings(SourceProductionContext context, ContextModel model)
    {
        var builder = ImmutableArray.CreateBuilder<DerivedTypeMappingModel>(model.DerivedTypeMappings.Length);
        var warnedBaseTypes = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);

        for (var i = 0; i < model.DerivedTypeMappings.Length; i++)
        {
            var mapping = model.DerivedTypeMappings[i];
            var baseType = mapping.BaseType;
            var derivedType = mapping.DerivedType;

            if (!IsAssignableTo(derivedType, baseType))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    InvalidDerivedTypeMapping,
                    mapping.Location ?? model.ContextSymbol.Locations.FirstOrDefault(),
                    derivedType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                    baseType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
                continue;
            }

            if (warnedBaseTypes.Add(baseType) && !HasYamlPolymorphicConfiguration(baseType))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    MissingYamlPolymorphicOnDerivedTypeMappingBase,
                    mapping.Location ?? model.ContextSymbol.Locations.FirstOrDefault(),
                    baseType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
            }

            builder.Add(mapping);
        }

        return builder.ToImmutable();
    }

    private static bool HasYamlPolymorphicConfiguration(ITypeSymbol typeSymbol)
    {
        foreach (var attribute in typeSymbol.GetAttributes())
        {
            var attributeName = attribute.AttributeClass?.ToDisplayString();
            if (string.Equals(attributeName, "SharpYaml.Serialization.YamlPolymorphicAttribute", StringComparison.Ordinal) ||
                string.Equals(attributeName, "SharpYaml.Serialization.YamlDerivedTypeAttribute", StringComparison.Ordinal) ||
                string.Equals(attributeName, "System.Text.Json.Serialization.JsonPolymorphicAttribute", StringComparison.Ordinal) ||
                string.Equals(attributeName, "System.Text.Json.Serialization.JsonDerivedTypeAttribute", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAssignableTo(ITypeSymbol typeSymbol, ITypeSymbol baseType)
    {
        if (SymbolEqualityComparer.Default.Equals(typeSymbol, baseType))
        {
            return true;
        }

        if (typeSymbol is not INamedTypeSymbol namedType)
        {
            return false;
        }

        for (var current = namedType.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
            {
                return true;
            }
        }

        foreach (var implementedInterface in namedType.AllInterfaces)
        {
            if (SymbolEqualityComparer.Default.Equals(implementedInterface, baseType))
            {
                return true;
            }
        }

        return false;
    }

    private static string? GetTypeInfoPropertyNameOverride(AttributeData attribute)
    {
        foreach (var namedArgument in attribute.NamedArguments)
        {
            if (string.Equals(namedArgument.Key, "TypeInfoPropertyName", StringComparison.Ordinal) &&
                namedArgument.Value.Value is string typeInfoPropertyName)
            {
                return typeInfoPropertyName;
            }
        }

        return null;
    }

    private static IEnumerable<ITypeSymbol> GetPolymorphicDerivedTypes(
        INamedTypeSymbol baseType,
        ImmutableArray<DerivedTypeMappingModel> contextMappings)
    {
        if (TryGetPolymorphismInfo(baseType, contextMappings, out var info))
        {
            for (var i = 0; i < info.DerivedTypes.Length; i++)
            {
                yield return info.DerivedTypes[i].DerivedType;
            }
        }
    }

    private readonly struct DerivedTypeInfoModel
    {
        public DerivedTypeInfoModel(ITypeSymbol derivedType, string? discriminator, string? tag)
        {
            DerivedType = derivedType;
            Discriminator = discriminator;
            Tag = tag;
        }

        public ITypeSymbol DerivedType { get; }

        public string? Discriminator { get; }

        public string? Tag { get; }
    }

    private sealed class PolymorphismInfoModel
    {
        public PolymorphismInfoModel(
            string? discriminatorPropertyNameOverride,
            int? discriminatorStyleOverrideValue,
            int? unknownDerivedTypeHandlingOverrideValue,
            ImmutableArray<DerivedTypeInfoModel> derivedTypes,
            ITypeSymbol? defaultDerivedType)
        {
            DiscriminatorPropertyNameOverride = discriminatorPropertyNameOverride;
            DiscriminatorStyleOverrideValue = discriminatorStyleOverrideValue;
            UnknownDerivedTypeHandlingOverrideValue = unknownDerivedTypeHandlingOverrideValue;
            DerivedTypes = derivedTypes;
            DefaultDerivedType = defaultDerivedType;
        }

        public string? DiscriminatorPropertyNameOverride { get; }

        public int? DiscriminatorStyleOverrideValue { get; }

        public int? UnknownDerivedTypeHandlingOverrideValue { get; }

        public ImmutableArray<DerivedTypeInfoModel> DerivedTypes { get; }

        public ITypeSymbol? DefaultDerivedType { get; }
    }

    private static bool TryGetPolymorphismInfo(
        INamedTypeSymbol baseType,
        ImmutableArray<DerivedTypeMappingModel> contextMappings,
        out PolymorphismInfoModel info)
    {
        string? discriminatorPropertyNameOverride = null;
        int? discriminatorStyleOverrideValue = null;
        int? unknownOverrideValue = null;
        int? yamlUnknownOverrideValue = null;

        var derivedTypes = ImmutableArray.CreateBuilder<DerivedTypeInfoModel>();
        var seenDerived = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        var seenDiscriminators = new HashSet<string>(StringComparer.Ordinal);
        var seenTags = new HashSet<string>(StringComparer.Ordinal);

        foreach (var attribute in baseType.GetAttributes())
        {
            var attributeName = attribute.AttributeClass?.ToDisplayString();
            if (string.Equals(attributeName, "SharpYaml.Serialization.YamlPolymorphicAttribute", StringComparison.Ordinal))
            {
                foreach (var pair in attribute.NamedArguments)
                {
                    if (string.Equals(pair.Key, "TypeDiscriminatorPropertyName", StringComparison.Ordinal) && pair.Value.Value is string name)
                    {
                        discriminatorPropertyNameOverride = name;
                    }
                    else if (string.Equals(pair.Key, "DiscriminatorStyle", StringComparison.Ordinal) && pair.Value.Value is int styleValue)
                    {
                        discriminatorStyleOverrideValue = styleValue == -1 ? null : styleValue;
                    }
                    else if (string.Equals(pair.Key, "UnknownDerivedTypeHandling", StringComparison.Ordinal) && pair.Value.Value is int unknownValue)
                    {
                        yamlUnknownOverrideValue = unknownValue;
                    }
                }
            }
            else if (string.Equals(attributeName, "System.Text.Json.Serialization.JsonPolymorphicAttribute", StringComparison.Ordinal))
            {
                foreach (var pair in attribute.NamedArguments)
                {
                    if (string.Equals(pair.Key, "TypeDiscriminatorPropertyName", StringComparison.Ordinal) && pair.Value.Value is string name)
                    {
                        discriminatorPropertyNameOverride = name;
                    }
                    else if (string.Equals(pair.Key, "UnknownDerivedTypeHandling", StringComparison.Ordinal) && pair.Value.Value is int unknownValue)
                    {
                        // JsonUnknownDerivedTypeHandling.FallBackToBaseType is treated as fallback; all other values fail.
                        unknownOverrideValue = unknownValue == 1 ? 1 : 0;
                    }
                }
            }
        }

        // YamlPolymorphicAttribute.UnknownDerivedTypeHandling takes priority over JsonPolymorphicAttribute
        // -1 is YamlUnknownDerivedTypeHandling.Unspecified
        if (yamlUnknownOverrideValue is not null && yamlUnknownOverrideValue.Value != -1)
        {
            unknownOverrideValue = yamlUnknownOverrideValue;
        }

        // YamlDerivedTypeAttribute(Type derivedType) or YamlDerivedTypeAttribute(Type derivedType, string|int discriminator) { string? Tag }
        ITypeSymbol? defaultDerivedType = null;
        foreach (var attribute in baseType.GetAttributes())
        {
            if (!string.Equals(attribute.AttributeClass?.ToDisplayString(), "SharpYaml.Serialization.YamlDerivedTypeAttribute", StringComparison.Ordinal))
            {
                continue;
            }

            if (attribute.ConstructorArguments.Length < 1)
            {
                continue;
            }

            var derivedArg = attribute.ConstructorArguments[0];
            if (derivedArg.Kind != TypedConstantKind.Type || derivedArg.Value is not ITypeSymbol derivedType)
            {
                continue;
            }

            string? discriminator = null;
            if (attribute.ConstructorArguments.Length >= 2)
            {
                discriminator = attribute.ConstructorArguments[1].Value switch
                {
                    string s => s,
                    int i => i.ToString(global::System.Globalization.CultureInfo.InvariantCulture),
                    _ => null,
                };
            }

            string? tag = null;
            foreach (var pair in attribute.NamedArguments)
            {
                if (string.Equals(pair.Key, "Tag", StringComparison.Ordinal) && pair.Value.Value is string tagValue)
                {
                    tag = tagValue;
                }
            }

            if (seenDerived.Add(derivedType))
            {
                if (discriminator is null && tag is null)
                {
                    defaultDerivedType = derivedType;
                }

                derivedTypes.Add(new DerivedTypeInfoModel(derivedType, discriminator, tag));
                if (discriminator is not null)
                {
                    seenDiscriminators.Add(discriminator);
                }

                if (tag is not null)
                {
                    seenTags.Add(tag);
                }
            }
        }

        // JsonDerivedTypeAttribute(Type derivedType) or JsonDerivedTypeAttribute(Type derivedType, string|int discriminator)
        foreach (var attribute in baseType.GetAttributes())
        {
            if (!string.Equals(attribute.AttributeClass?.ToDisplayString(), "System.Text.Json.Serialization.JsonDerivedTypeAttribute", StringComparison.Ordinal))
            {
                continue;
            }

            if (attribute.ConstructorArguments.Length < 1)
            {
                continue;
            }

            var derivedArg = attribute.ConstructorArguments[0];
            if (derivedArg.Kind != TypedConstantKind.Type || derivedArg.Value is not ITypeSymbol derivedType)
            {
                continue;
            }

            string? discriminator = null;
            if (attribute.ConstructorArguments.Length >= 2)
            {
                discriminator = attribute.ConstructorArguments[1].Value switch
                {
                    string s => s,
                    int i => i.ToString(global::System.Globalization.CultureInfo.InvariantCulture),
                    _ => null,
                };
            }

            var isDefaultMapping = discriminator is null;
            if (CanAddLowerPrecedenceMapping(
                derivedType,
                discriminator,
                tag: null,
                isDefaultMapping,
                defaultDerivedType,
                seenDerived,
                seenDiscriminators,
                seenTags))
            {
                if (isDefaultMapping)
                {
                    defaultDerivedType ??= derivedType;
                }

                derivedTypes.Add(new DerivedTypeInfoModel(derivedType, discriminator, tag: null));
                if (discriminator is not null)
                {
                    seenDiscriminators.Add(discriminator);
                }
            }
        }

        for (var i = 0; i < contextMappings.Length; i++)
        {
            var mapping = contextMappings[i];
            if (!SymbolEqualityComparer.Default.Equals(mapping.BaseType, baseType))
            {
                continue;
            }

            var isDefaultMapping = mapping.Discriminator is null && mapping.Tag is null;
            if (!CanAddLowerPrecedenceMapping(
                mapping.DerivedType,
                mapping.Discriminator,
                mapping.Tag,
                isDefaultMapping,
                defaultDerivedType,
                seenDerived,
                seenDiscriminators,
                seenTags))
            {
                continue;
            }

            if (isDefaultMapping)
            {
                defaultDerivedType ??= mapping.DerivedType;
            }

            derivedTypes.Add(new DerivedTypeInfoModel(mapping.DerivedType, mapping.Discriminator, mapping.Tag));
            if (mapping.Discriminator is not null)
            {
                seenDiscriminators.Add(mapping.Discriminator);
            }

            if (mapping.Tag is not null)
            {
                seenTags.Add(mapping.Tag);
            }
        }

        if (derivedTypes.Count == 0 && discriminatorPropertyNameOverride is null && discriminatorStyleOverrideValue is null)
        {
            info = null!;
            return false;
        }

        info = new PolymorphismInfoModel(
            discriminatorPropertyNameOverride,
            discriminatorStyleOverrideValue,
            unknownOverrideValue,
            derivedTypes.ToImmutable(),
            defaultDerivedType);
        return true;
    }

    private static bool CanAddLowerPrecedenceMapping(
        ITypeSymbol derivedType,
        string? discriminator,
        string? tag,
        bool isDefaultMapping,
        ITypeSymbol? defaultDerivedType,
        HashSet<ITypeSymbol> seenDerived,
        HashSet<string> seenDiscriminators,
        HashSet<string> seenTags)
    {
        if (seenDerived.Contains(derivedType))
        {
            return false;
        }

        if (isDefaultMapping)
        {
            if (defaultDerivedType is not null)
            {
                return false;
            }
        }
        else if (discriminator is not null && seenDiscriminators.Contains(discriminator))
        {
            return false;
        }

        if (tag is not null && seenTags.Contains(tag))
        {
            return false;
        }

        return true;
    }

    private static ImmutableArray<string> CreateTypeInfoPropertyNames(ContextModel model, ImmutableArray<ITypeSymbol> types)
    {
        var names = ImmutableArray.CreateBuilder<string>(types.Length);
        var usedNames = new HashSet<string>(StringComparer.Ordinal);
        var requestedNames = new Dictionary<ITypeSymbol, string>(SymbolEqualityComparer.Default);

        for (var i = 0; i < model.SerializableTypes.Length; i++)
        {
            var requestedName = model.SerializableTypes[i].TypeInfoPropertyName;
            if (!string.IsNullOrWhiteSpace(requestedName) &&
                !requestedNames.ContainsKey(model.SerializableTypes[i].TypeSymbol))
            {
                requestedNames.Add(model.SerializableTypes[i].TypeSymbol, requestedName!);
            }
        }

        foreach (var member in model.ContextSymbol.GetMembers())
        {
            usedNames.Add(member.Name);
        }

        usedNames.Add("Default");
        usedNames.Add("Options");
        usedNames.Add("TypeInfo");
        usedNames.Add("GetTypeInfo");

        for (var i = 0; i < types.Length; i++)
        {
            var baseName = requestedNames.TryGetValue(types[i], out var requestedName)
                ? SanitizeTypeInfoPropertyName(requestedName)
                : SanitizeTypeInfoPropertyName(BuildTypeInfoPropertyBaseName(types[i]));
            if (string.IsNullOrEmpty(baseName))
            {
                baseName = "TypeInfo";
            }

            var candidate = baseName;
            var suffix = 1;
            while (!SyntaxFacts.IsValidIdentifier(candidate) || usedNames.Contains(candidate))
            {
                candidate = baseName + suffix.ToString();
                suffix++;
            }

            usedNames.Add(candidate);
            names.Add(candidate);
        }

        return names.ToImmutable();
    }

    private static string BuildTypeInfoPropertyBaseName(ITypeSymbol typeSymbol)
    {
        if (typeSymbol is IArrayTypeSymbol arrayType)
        {
            var elementName = BuildTypeInfoPropertyBaseName(arrayType.ElementType);
            return arrayType.Rank == 1
                ? elementName + "Array"
                : elementName + arrayType.Rank.ToString() + "DArray";
        }

        if (typeSymbol is INamedTypeSymbol namedType)
        {
            if (namedType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T && namedType.TypeArguments.Length == 1)
            {
                return "Nullable" + BuildTypeInfoPropertyBaseName(namedType.TypeArguments[0]);
            }

            var name = new StringBuilder();
            AppendContainingTypeNames(name, namedType.ContainingType);
            name.Append(StripGenericArity(namedType.Name));
            if (namedType.IsGenericType)
            {
                for (var i = 0; i < namedType.TypeArguments.Length; i++)
                {
                    name.Append(BuildTypeInfoPropertyBaseName(namedType.TypeArguments[i]));
                }
            }

            return name.ToString();
        }

        if (!string.IsNullOrEmpty(typeSymbol.Name))
        {
            return typeSymbol.Name;
        }

        return typeSymbol.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
    }

    private static void AppendContainingTypeNames(StringBuilder builder, INamedTypeSymbol? containingType)
    {
        if (containingType is null)
        {
            return;
        }

        AppendContainingTypeNames(builder, containingType.ContainingType);
        builder.Append(StripGenericArity(containingType.Name));
    }

    private static string StripGenericArity(string typeName)
    {
        var tickIndex = typeName.IndexOf('`');
        return tickIndex >= 0 ? typeName.Substring(0, tickIndex) : typeName;
    }

    private static string SanitizeTypeInfoPropertyName(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "TypeInfo";
        }

        var builder = new StringBuilder(text.Length + 1);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsLetterOrDigit(c) || c == '_')
            {
                builder.Append(c);
            }
        }

        if (builder.Length == 0)
        {
            return "TypeInfo";
        }

        if (!char.IsLetter(builder[0]) && builder[0] != '_')
        {
            builder.Insert(0, '_');
        }

        var candidate = builder.ToString();
        if (SyntaxFacts.GetKeywordKind(candidate) != SyntaxKind.None)
        {
            candidate += "Value";
        }

        return candidate;
    }

    private static void ApplyJsonSourceGenerationOptionsAttribute(AttributeData attribute, SourceGenerationOptionsModel model)
    {
        foreach (var argument in attribute.NamedArguments)
        {
            switch (argument.Key)
            {
                case "WriteIndented":
                    model.WriteIndented = argument.Value.Value as bool?;
                    break;
                case "IndentSize":
                    model.IndentSize = argument.Value.Value as int?;
                    break;
                case "PropertyNameCaseInsensitive":
                    model.PropertyNameCaseInsensitive = argument.Value.Value as bool?;
                    break;
                case "DefaultIgnoreCondition":
                    model.DefaultIgnoreCondition = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "PropertyNamingPolicy":
                    model.PropertyNamingPolicy = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "DictionaryKeyPolicy":
                    model.DictionaryKeyPolicy = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "PreferredObjectCreationHandling":
                    model.PreferredObjectCreationHandling = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
            }
        }
    }

    private static void ApplyYamlSourceGenerationOptionsAttribute(AttributeData attribute, SourceGenerationOptionsModel model)
    {
        foreach (var argument in attribute.NamedArguments)
        {
            switch (argument.Key)
            {
                case "WriteIndented":
                    model.WriteIndented = argument.Value.Value as bool?;
                    break;
                case "IndentSize":
                    model.IndentSize = argument.Value.Value as int?;
                    break;
                case "PropertyNameCaseInsensitive":
                    model.PropertyNameCaseInsensitive = argument.Value.Value as bool?;
                    break;
                case "DefaultIgnoreCondition":
                    model.DefaultIgnoreCondition = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "PropertyNamingPolicy":
                    model.PropertyNamingPolicy = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "DictionaryKeyPolicy":
                    model.DictionaryKeyPolicy = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "MappingOrder":
                    model.MappingOrder = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "BlockSequenceMappingStyle":
                    model.BlockSequenceMappingStyle = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "BlockSequenceSequenceStyle":
                    model.BlockSequenceSequenceStyle = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "Schema":
                    model.Schema = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "UseSchema":
                    model.UseSchema = argument.Value.Value as bool?;
                    break;
                case "UnmappedMemberHandling":
                    model.UnmappedMemberHandling = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "PreferredObjectCreationHandling":
                    model.PreferredObjectCreationHandling = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "DuplicateKeyHandling":
                    model.DuplicateKeyHandling = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "UnsafeAllowDeserializeFromTagTypeName":
                    model.UnsafeAllowDeserializeFromTagTypeName = argument.Value.Value as bool?;
                    break;
                case "GenerationMode":
                    model.GenerationMode = argument.Value.Value as int?;
                    break;
                case "ReferenceHandling":
                    model.ReferenceHandling = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "SourceName":
                    model.SourceName = argument.Value.Value as string;
                    break;
                case "PreferPlainStyle":
                    model.PreferPlainStyle = argument.Value.Value as bool?;
                    break;
                case "PreferQuotedForAmbiguousScalars":
                    model.PreferQuotedForAmbiguousScalars = argument.Value.Value as bool?;
                    break;
                case "AllowColonInPlainKeys":
                    model.AllowColonInPlainKeys = argument.Value.Value as bool?;
                    break;
                case "DiscriminatorStyle":
                    model.DiscriminatorStyle = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "TypeDiscriminatorPropertyName":
                    model.TypeDiscriminatorPropertyName = argument.Value.Value as string;
                    break;
                case "UnknownDerivedTypeHandling":
                    model.UnknownDerivedTypeHandling = NormalizeEnumName(argument.Value.ToCSharpString());
                    break;
                case "Converters":
                    if (argument.Value.Kind == TypedConstantKind.Array)
                    {
                        var builder = ImmutableArray.CreateBuilder<ITypeSymbol>();
                        foreach (var item in argument.Value.Values)
                        {
                            if (item.Kind == TypedConstantKind.Type && item.Value is ITypeSymbol converterType)
                            {
                                builder.Add(converterType);
                            }
                        }

                        model.ConverterTypes = builder.ToImmutable();
                    }
                    break;
            }
        }
    }

    private static string? NormalizeEnumName(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var text = value.ToString();
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var lastDot = text.LastIndexOf('.');
        return lastDot >= 0 && lastDot < text.Length - 1 ? text.Substring(lastDot + 1) : text;
    }

    private static string? TryGetJsonUnmappedMemberHandlingOverride(INamedTypeSymbol typeSymbol)
    {
        foreach (var attribute in typeSymbol.GetAttributes())
        {
            if (!string.Equals(attribute.AttributeClass?.ToDisplayString(), "System.Text.Json.Serialization.JsonUnmappedMemberHandlingAttribute", StringComparison.Ordinal))
            {
                continue;
            }

            if (attribute.ConstructorArguments.Length != 0)
            {
                return NormalizeEnumName(attribute.ConstructorArguments[0].ToCSharpString());
            }

            foreach (var argument in attribute.NamedArguments)
            {
                if (string.Equals(argument.Key, "UnmappedMemberHandling", StringComparison.Ordinal))
                {
                    return NormalizeEnumName(argument.Value.ToCSharpString());
                }
            }
        }

        return null;
    }

    private static string? GetObjectCreationHandling(ISymbol member)
    {
        foreach (var attribute in member.GetAttributes())
        {
            if (!string.Equals(attribute.AttributeClass?.ToDisplayString(), "System.Text.Json.Serialization.JsonObjectCreationHandlingAttribute", StringComparison.Ordinal))
            {
                continue;
            }

            if (attribute.ConstructorArguments.Length != 0)
            {
                return NormalizeEnumName(attribute.ConstructorArguments[0].ToCSharpString());
            }

            foreach (var argument in attribute.NamedArguments)
            {
                if (string.Equals(argument.Key, "Handling", StringComparison.Ordinal))
                {
                    return NormalizeEnumName(argument.Value.ToCSharpString());
                }
            }
        }

        return null;
    }

    private static (string? MappingStyle, string? SequenceStyle) GetBlockSequenceItemStyles(ISymbol member)
    {
        foreach (var attribute in member.GetAttributes())
        {
            if (!string.Equals(attribute.AttributeClass?.ToDisplayString(), "SharpYaml.Serialization.YamlBlockSequenceItemStyleAttribute", StringComparison.Ordinal))
            {
                continue;
            }

            string? mappingStyle = null;
            string? sequenceStyle = null;
            if (attribute.ConstructorArguments.Length == 1)
            {
                mappingStyle = NormalizeEnumName(attribute.ConstructorArguments[0].ToCSharpString());
            }

            foreach (var argument in attribute.NamedArguments)
            {
                if (string.Equals(argument.Key, "MappingStyle", StringComparison.Ordinal))
                {
                    mappingStyle = NormalizeEnumName(argument.Value.ToCSharpString());
                }
                else if (string.Equals(argument.Key, "SequenceStyle", StringComparison.Ordinal))
                {
                    sequenceStyle = NormalizeEnumName(argument.Value.ToCSharpString());
                }
            }

            return (mappingStyle, sequenceStyle);
        }

        return (null, null);
    }

    private static string? TryGetJsonObjectCreationHandlingOverride(INamedTypeSymbol typeSymbol)
    {
        foreach (var attribute in typeSymbol.GetAttributes())
        {
            if (!string.Equals(attribute.AttributeClass?.ToDisplayString(), "System.Text.Json.Serialization.JsonObjectCreationHandlingAttribute", StringComparison.Ordinal))
            {
                continue;
            }

            if (attribute.ConstructorArguments.Length != 0)
            {
                return NormalizeEnumName(attribute.ConstructorArguments[0].ToCSharpString());
            }

            foreach (var argument in attribute.NamedArguments)
            {
                if (string.Equals(argument.Key, "Handling", StringComparison.Ordinal))
                {
                    return NormalizeEnumName(argument.Value.ToCSharpString());
                }
            }
        }

        return null;
    }

    private static void AppendOptionAssignments(StringBuilder builder, SourceGenerationOptionsModel options)
    {
        if (options.WriteIndented.HasValue)
        {
            builder.Append("            WriteIndented = ")
                .Append(options.WriteIndented.Value ? "true" : "false")
                .AppendLine(",");
        }

        if (options.IndentSize.HasValue)
        {
            builder.Append("            IndentSize = ")
                .Append(options.IndentSize.Value)
                .AppendLine(",");
        }

        if (options.PropertyNameCaseInsensitive.HasValue)
        {
            builder.Append("            PropertyNameCaseInsensitive = ")
                .Append(options.PropertyNameCaseInsensitive.Value ? "true" : "false")
                .AppendLine(",");
        }

        if (!string.IsNullOrEmpty(options.DefaultIgnoreCondition))
        {
            builder.Append("            DefaultIgnoreCondition = global::SharpYaml.YamlIgnoreCondition.")
                .Append(options.DefaultIgnoreCondition)
                .AppendLine(",");
        }

        if (!string.IsNullOrEmpty(options.PropertyNamingPolicy))
        {
            builder.Append("            PropertyNamingPolicy = global::System.Text.Json.JsonNamingPolicy.")
                .Append(options.PropertyNamingPolicy)
                .AppendLine(",");
        }

        if (!string.IsNullOrEmpty(options.DictionaryKeyPolicy))
        {
            builder.Append("            DictionaryKeyPolicy = global::System.Text.Json.JsonNamingPolicy.")
                .Append(options.DictionaryKeyPolicy)
                .AppendLine(",");
        }

        if (options.SourceName is { Length: > 0 } sourceName)
        {
            builder.Append("            SourceName = ")
                .Append(ToLiteral(sourceName))
                .AppendLine(",");
        }

        if (!string.IsNullOrEmpty(options.MappingOrder))
        {
            builder.Append("            MappingOrder = global::SharpYaml.YamlMappingOrderPolicy.")
                .Append(options.MappingOrder)
                .AppendLine(",");
        }

        if (!string.IsNullOrEmpty(options.BlockSequenceMappingStyle))
        {
            builder.Append("            BlockSequenceMappingStyle = global::SharpYaml.YamlSequenceItemStyle.")
                .Append(options.BlockSequenceMappingStyle)
                .AppendLine(",");
        }

        if (!string.IsNullOrEmpty(options.BlockSequenceSequenceStyle))
        {
            builder.Append("            BlockSequenceSequenceStyle = global::SharpYaml.YamlSequenceItemStyle.")
                .Append(options.BlockSequenceSequenceStyle)
                .AppendLine(",");
        }

        if (!string.IsNullOrEmpty(options.Schema))
        {
            builder.Append("            Schema = global::SharpYaml.YamlSchemaKind.")
                .Append(options.Schema)
                .AppendLine(",");
        }

        if (options.UseSchema.HasValue)
        {
            builder.Append("            UseSchema = ")
                .Append(options.UseSchema.Value ? "true" : "false")
                .AppendLine(",");
        }

        if (!string.IsNullOrEmpty(options.UnmappedMemberHandling))
        {
            builder.Append("            UnmappedMemberHandling = global::System.Text.Json.Serialization.JsonUnmappedMemberHandling.")
                .Append(options.UnmappedMemberHandling)
                .AppendLine(",");
        }

        if (!string.IsNullOrEmpty(options.PreferredObjectCreationHandling))
        {
            builder.Append("            PreferredObjectCreationHandling = global::System.Text.Json.Serialization.JsonObjectCreationHandling.")
                .Append(options.PreferredObjectCreationHandling)
                .AppendLine(",");
        }

        if (!string.IsNullOrEmpty(options.DuplicateKeyHandling))
        {
            builder.Append("            DuplicateKeyHandling = global::SharpYaml.YamlDuplicateKeyHandling.")
                .Append(options.DuplicateKeyHandling)
                .AppendLine(",");
        }

        if (options.UnsafeAllowDeserializeFromTagTypeName.HasValue)
        {
            builder.Append("            UnsafeAllowDeserializeFromTagTypeName = ")
                .Append(options.UnsafeAllowDeserializeFromTagTypeName.Value ? "true" : "false")
                .AppendLine(",");
        }

        if (!string.IsNullOrEmpty(options.ReferenceHandling))
        {
            builder.Append("            ReferenceHandling = global::SharpYaml.YamlReferenceHandling.")
                .Append(options.ReferenceHandling)
                .AppendLine(",");
        }

        if (options.PreferPlainStyle.HasValue || options.PreferQuotedForAmbiguousScalars.HasValue || options.AllowColonInPlainKeys.HasValue)
        {
            builder.AppendLine("            ScalarStylePreferences = new global::SharpYaml.YamlScalarStylePreferences");
            builder.AppendLine("            {");
            if (options.PreferPlainStyle.HasValue)
            {
                builder.Append("                PreferPlainStyle = ")
                    .Append(options.PreferPlainStyle.Value ? "true" : "false")
                    .AppendLine(",");
            }

            if (options.PreferQuotedForAmbiguousScalars.HasValue)
            {
                builder.Append("                PreferQuotedForAmbiguousScalars = ")
                    .Append(options.PreferQuotedForAmbiguousScalars.Value ? "true" : "false")
                    .AppendLine(",");
            }

            if (options.AllowColonInPlainKeys.HasValue)
            {
                builder.Append("                AllowColonInPlainKeys = ")
                    .Append(options.AllowColonInPlainKeys.Value ? "true" : "false")
                    .AppendLine(",");
            }

            builder.AppendLine("            },");
        }

        if (!string.IsNullOrEmpty(options.DiscriminatorStyle) ||
            options.TypeDiscriminatorPropertyName is not null ||
            !string.IsNullOrEmpty(options.UnknownDerivedTypeHandling))
        {
            builder.AppendLine("            PolymorphismOptions = new global::SharpYaml.YamlPolymorphismOptions");
            builder.AppendLine("            {");
            if (!string.IsNullOrEmpty(options.DiscriminatorStyle))
            {
                builder.Append("                DiscriminatorStyle = global::SharpYaml.YamlTypeDiscriminatorStyle.")
                    .Append(options.DiscriminatorStyle)
                    .AppendLine(",");
            }

            if (options.TypeDiscriminatorPropertyName is string typeDiscriminatorPropertyName)
            {
                builder.Append("                TypeDiscriminatorPropertyName = ")
                    .Append(ToLiteral(typeDiscriminatorPropertyName))
                    .AppendLine(",");
            }

            if (!string.IsNullOrEmpty(options.UnknownDerivedTypeHandling))
            {
                builder.Append("                UnknownDerivedTypeHandling = global::SharpYaml.YamlUnknownDerivedTypeHandling.")
                    .Append(options.UnknownDerivedTypeHandling)
                    .AppendLine(",");
            }

            builder.AppendLine("            },");
        }

        if (!options.ConverterTypes.IsDefaultOrEmpty)
        {
            builder.AppendLine("            Converters = new global::SharpYaml.Serialization.YamlConverter[]");
            builder.AppendLine("            {");
            for (var i = 0; i < options.ConverterTypes.Length; i++)
            {
                builder.Append("                ").Append(GetSourceGenerationConverterFieldName(i)).AppendLine(",");
            }
            builder.AppendLine("            },");
        }
    }

    private static string ToLiteral(string value)
        => "@\"" + value.Replace("\"", "\"\"") + "\"";

    private static string GetStableIdentifierSuffix(string value)
    {
        unchecked
        {
            uint hash = 2166136261;
            for (var i = 0; i < value.Length; i++)
            {
                hash ^= value[i];
                hash *= 16777619;
            }

            return hash.ToString("X8", global::System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    private static string TrimGlobalPrefix(string fullyQualified)
        => fullyQualified.StartsWith("global::", StringComparison.Ordinal) ? fullyQualified.Substring("global::".Length) : fullyQualified;
}
