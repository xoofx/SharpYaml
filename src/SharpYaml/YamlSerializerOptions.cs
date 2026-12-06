// // Copyright (c) Alexandre Mutel. All rights reserved.
// // Licensed under the MIT license.
// // See LICENSE.txt file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using SharpYaml.Serialization;

namespace SharpYaml;

/// <summary>
/// Configures the behavior of <see cref="YamlSerializer"/> operations.
/// </summary>
public sealed record YamlSerializerOptions
{
    private static readonly YamlConverter[] s_emptyConverters = [];
    private static readonly ReadOnlyCollection<YamlConverter> s_emptyConvertersReadOnly = Array.AsReadOnly(s_emptyConverters);

    /// <summary>
    /// Gets a default options instance.
    /// </summary>
    public static YamlSerializerOptions Default { get; } = new();

    private YamlConverter[] _converters = s_emptyConverters;
    private readonly ReadOnlyCollection<YamlConverter> _convertersReadOnly = s_emptyConvertersReadOnly;

    // Not readonly: the slot creates what it holds when it is first used.
    private YamlSerializerOptionsCache.Slot _cache;

    /// <summary>Gets what the serializer resolved for these options and uses again, such as the converter of each type.</summary>
    internal YamlSerializerOptionsCache Cache => _cache.Get(this);

    /// <summary>
    /// Gets the custom converters.
    /// </summary>
    /// <remarks>
    /// Converters are evaluated in order and take precedence over built-in converters.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A converter entry is <see langword="null"/>.</exception>
    public IReadOnlyList<YamlConverter> Converters
    {
        get => _convertersReadOnly;
        init
        {
            ArgumentGuard.ThrowIfNull(value);
            if (value.Count == 0)
            {
                _converters = s_emptyConverters;
                _convertersReadOnly = s_emptyConvertersReadOnly;
                return;
            }

            var copy = new YamlConverter[value.Count];
            for (var i = 0; i < value.Count; i++)
            {
                var converter = value[i];
                if (converter is null)
                {
                    throw new ArgumentException("Converters cannot contain null entries.", nameof(value));
                }

                copy[i] = converter;
            }

            _converters = copy;
            _convertersReadOnly = Array.AsReadOnly(copy);
        }
    }

    /// <summary>
    /// Gets or sets the policy used to convert CLR property names.
    /// </summary>
    public JsonNamingPolicy? PropertyNamingPolicy { get; init; }

    /// <summary>
    /// Gets or sets an optional name for the YAML source.
    /// </summary>
    /// <remarks>
    /// This value is used to annotate <see cref="YamlException"/> messages with a source name
    /// (for example, a file path) when reporting parse errors.
    /// </remarks>
    public string? SourceName { get; init; }

    /// <summary>
    /// Gets or sets the policy used to convert dictionary keys during serialization.
    /// </summary>
    public JsonNamingPolicy? DictionaryKeyPolicy { get; init; }

    /// <summary>
    /// Gets or sets a value indicating whether property name matching is case-insensitive.
    /// </summary>
    public bool PropertyNameCaseInsensitive { get; init; }

    /// <summary>
    /// Gets or sets how unmapped YAML members are handled during object deserialization.
    /// </summary>
    /// <remarks>
    /// This matches <see cref="JsonSerializerOptions.UnmappedMemberHandling"/> behavior from <c>System.Text.Json</c>.
    /// Extension data members still capture unmatched properties when present.
    /// </remarks>
    public JsonUnmappedMemberHandling UnmappedMemberHandling { get; init; } = JsonUnmappedMemberHandling.Skip;

    /// <summary>
    /// Gets or sets a callback invoked for every YAML mapping key that could not be mapped to a member during deserialization.
    /// </summary>
    /// <remarks>
    /// The callback runs for keys that are skipped and for keys stored by a <see cref="Serialization.YamlExtensionDataAttribute"/> member
    /// (see <see cref="Serialization.YamlUnmappedMember.IsCapturedByExtensionData"/>), as they are encountered.
    /// It is not invoked for a key that throws because <see cref="UnmappedMemberHandling"/> is <see cref="JsonUnmappedMemberHandling.Disallow"/>.
    /// When this property is <see langword="null"/> (the default) unmapped members cost nothing extra.
    /// </remarks>
    public Action<Serialization.YamlUnmappedMember>? UnmappedMemberCallback { get; init; }

    /// <summary>
    /// Gets or sets a callback invoked once at the end of a <see cref="YamlSerializer"/> deserialization call with every
    /// unmapped member that was reported, in document order.
    /// </summary>
    /// <remarks>
    /// The callback is only invoked when at least one unmapped member was found, and may throw to fail the deserialization.
    /// It is invoked by the <c>YamlSerializer.Deserialize</c> and <c>TryDeserialize</c> methods, not by direct <see cref="Serialization.YamlReader"/> usage.
    /// </remarks>
    public Action<IReadOnlyList<Serialization.YamlUnmappedMember>>? UnmappedMembersFinalizer { get; init; }

    /// <summary>
    /// Gets or sets what happens when a converter rejects a value during deserialization: the value of a member or
    /// constructor argument, a collection element or the value of a dictionary entry.
    /// </summary>
    /// <remarks>
    /// The default, <see cref="YamlInvalidValueHandling.FailFast"/>, throws at the first rejected value. The other modes
    /// skip a value its converter rejected before consuming any of it, leave the member or argument at its default or
    /// drop the collection element or dictionary entry, and keep reading; see <see cref="YamlInvalidValueHandling"/> for
    /// what is recoverable. This is the counterpart of <see cref="UnmappedMemberHandling"/> for values whose key is
    /// known.
    /// </remarks>
    public YamlInvalidValueHandling InvalidValueHandling { get; init; } = YamlInvalidValueHandling.FailFast;

    /// <summary>
    /// Gets or sets a callback invoked for every value that was rejected by its converter and skipped during deserialization.
    /// </summary>
    /// <remarks>
    /// The callback runs as the values are encountered, under <see cref="YamlInvalidValueHandling.FailAtEnd"/> and
    /// <see cref="YamlInvalidValueHandling.Skip"/> alone; under <see cref="YamlInvalidValueHandling.FailFast"/> the first
    /// rejected value throws and the callback is not invoked. This is the counterpart of <see cref="UnmappedMemberCallback"/>.
    /// </remarks>
    public Action<Serialization.YamlInvalidValue>? InvalidValueCallback { get; init; }

    /// <summary>
    /// Gets or sets a callback invoked once at the end of a <see cref="YamlSerializer"/> deserialization call with every
    /// value that was rejected and skipped, in document order.
    /// </summary>
    /// <remarks>
    /// The callback is only invoked when at least one value was skipped, and runs before the
    /// <see cref="YamlInvalidValuesException"/> that <see cref="YamlInvalidValueHandling.FailAtEnd"/> throws. It may throw to
    /// replace that exception, or to fail a call that <see cref="YamlInvalidValueHandling.Skip"/> would let succeed.
    /// It is invoked by the <c>YamlSerializer.Deserialize</c> and <c>TryDeserialize</c> methods, not by direct
    /// <see cref="Serialization.YamlReader"/> usage. This is the counterpart of <see cref="UnmappedMembersFinalizer"/>.
    /// </remarks>
    public Action<IReadOnlyList<Serialization.YamlInvalidValue>>? InvalidValuesFinalizer { get; init; }

    /// <summary>
    /// Gets or sets the preferred object creation handling for properties and fields during deserialization.
    /// </summary>
    /// <remarks>
    /// This mirrors <see cref="JsonSerializerOptions.PreferredObjectCreationHandling"/> from <c>System.Text.Json</c>.
    /// Member-level <see cref="JsonObjectCreationHandlingAttribute"/> overrides this setting, while a type-level
    /// <see cref="JsonObjectCreationHandlingAttribute"/> applies it as the default for members on that type.
    /// The default behavior is <see cref="JsonObjectCreationHandling.Replace"/>.
    /// </remarks>
    public JsonObjectCreationHandling PreferredObjectCreationHandling { get; init; } = JsonObjectCreationHandling.Replace;

    /// <summary>
    /// Gets or sets the default ignore condition for null/default values.
    /// </summary>
    public YamlIgnoreCondition DefaultIgnoreCondition { get; init; }

    /// <summary>
    /// Gets or sets a value indicating whether output should be indented.
    /// </summary>
    public bool WriteIndented { get; init; } = true;

    /// <summary>
    /// Gets or sets the number of spaces to use when <see cref="WriteIndented"/> is enabled.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Value is less than 1.</exception>
    public int IndentSize
    {
        get;
        init
        {
            if (value < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Indent size must be at least 1.");
            }

            field = value;
        }
    } = 2;

    /// <summary>
    /// Gets or sets member ordering behavior for emitted mappings.
    /// </summary>
    public YamlMappingOrderPolicy MappingOrder { get; init; } = YamlMappingOrderPolicy.Declaration;

    /// <summary>
    /// Gets or sets how mappings are emitted when they appear as items in block sequences.
    /// </summary>
    /// <remarks>
    /// The default is <see cref="YamlSequenceItemStyle.Compact"/>, which emits the first mapping key on the same
    /// line as the sequence dash when possible.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Value is not a defined <see cref="YamlSequenceItemStyle"/>.</exception>
    public YamlSequenceItemStyle BlockSequenceMappingStyle
    {
        get;
        init
        {
            ValidateSequenceItemStyle(value, nameof(value));
            field = value;
        }
    } = YamlSequenceItemStyle.Compact;

    /// <summary>
    /// Gets or sets how nested sequences are emitted when they appear as items in block sequences.
    /// </summary>
    /// <remarks>
    /// The default is <see cref="YamlSequenceItemStyle.Expanded"/>, which keeps nested sequence items on lines
    /// following the parent sequence dash.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Value is not a defined <see cref="YamlSequenceItemStyle"/>.</exception>
    public YamlSequenceItemStyle BlockSequenceSequenceStyle
    {
        get;
        init
        {
            ValidateSequenceItemStyle(value, nameof(value));
            field = value;
        }
    } = YamlSequenceItemStyle.Expanded;

    /// <summary>
    /// Gets or sets the schema used for scalar resolution.
    /// </summary>
    public YamlSchemaKind Schema { get; init; } = YamlSchemaKind.Core;

    /// <summary>
    /// Gets or sets a value indicating whether scalar deserialization should resolve through <see cref="Schema"/>.
    /// </summary>
    /// <remarks>
    /// When <see langword="false"/>, built-in converters use a fast span-based path for common YAML 1.2 scalars while still honoring quoted scalars as strings.
    /// When <see langword="true"/>, scalar resolution goes through the selected <see cref="Schema"/>.
    /// </remarks>
    public bool UseSchema { get; init; }

    /// <summary>
    /// Gets or sets behavior when duplicate mapping keys are encountered while reading.
    /// </summary>
    public YamlDuplicateKeyHandling DuplicateKeyHandling { get; init; } = YamlDuplicateKeyHandling.Error;

    /// <summary>
    /// Gets or sets a value indicating whether unregistered runtime type names from YAML tags are allowed during deserialization.
    /// </summary>
    /// <remarks>
    /// Enabling this option allows tag-based type name activation and should only be used with trusted YAML input.
    /// </remarks>
    public bool UnsafeAllowDeserializeFromTagTypeName { get; init; }

    /// <summary>
    /// Gets or sets a value indicating whether colons not followed by whitespace are allowed in plain scalar keys.
    /// </summary>
    /// <remarks>
    /// Enabling this option affects mapping keys only. Scalar values and keys with a colon followed by whitespace or
    /// at the end are still emitted with quotes.
    /// </remarks>
    public bool UnsafeAllowColonInPlainScalarKeys { get; init; }

    /// <summary>
    /// Gets scalar style preferences for serialization.
    /// </summary>
    /// <exception cref="ArgumentNullException">Value is <see langword="null"/>.</exception>
    public YamlScalarStylePreferences ScalarStylePreferences
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(value));
    } = new();

    /// <summary>
    /// Gets polymorphism options.
    /// </summary>
    /// <exception cref="ArgumentNullException">Value is <see langword="null"/>.</exception>
    public YamlPolymorphismOptions PolymorphismOptions
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(value));
    } = new();

    /// <summary>
    /// Gets or sets object reference handling behavior.
    /// </summary>
    /// <remarks>
    /// Aliases deserialize with every value: each alias is read as a copy of its anchored node, except that under
    /// <see cref="YamlReferenceHandling.Preserve"/> an alias resolves to the same object as its anchored mapping or
    /// sequence, which also lets an object contain itself.
    /// </remarks>
    public YamlReferenceHandling ReferenceHandling { get; init; }

    /// <summary>
    /// Gets or sets the maximum number of nodes that aliases can expand to during one deserialization.
    /// </summary>
    /// <remarks>
    /// A value of <c>0</c> uses the default limit of 100,000. Each scalar, mapping and sequence that an alias reads as a
    /// copy of its anchored node counts, nested aliases included, which bounds documents that nest aliases to expand
    /// exponentially. Within a replay, an alias that reuses an object under <see cref="YamlReferenceHandling.Preserve"/>
    /// counts as one node. Aliases in the original input that reuse objects do not expand and do not consume the budget.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Value is less than 0.</exception>
    public int MaxAliasExpansion
    {
        get;
        init
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Max alias expansion must be greater than or equal to 0.");
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets or sets the maximum allowed nesting depth for YAML mappings and sequences during serialization and deserialization.
    /// </summary>
    /// <remarks>
    /// A value of <c>0</c> uses the default limit of 64.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Value is less than 0.</exception>
    public int MaxDepth
    {
        get;
        init
        {
            YamlDepthHelper.ValidateMaxDepth(value, nameof(value));
            field = value;
        }
    }

    /// <summary>
    /// Gets or sets a metadata resolver used to retrieve <see cref="YamlTypeInfo"/> instances.
    /// </summary>
    /// <remarks>
    /// When this is a source-generated <see cref="SharpYaml.Serialization.YamlSerializerContext"/> and this options
    /// instance differs from the context's own options, generated metadata may be initialized for this options
    /// instance. Cache and reuse the resulting <see cref="YamlTypeInfo"/> for repeated operations with the same
    /// runtime converter set.
    /// </remarks>
    public IYamlTypeInfoResolver? TypeInfoResolver { get; init; }

    internal int EffectiveMaxDepth => YamlDepthHelper.GetEffectiveMaxDepth(MaxDepth);

    internal int EffectiveMaxAliasExpansion => MaxAliasExpansion == 0 ? 100_000 : MaxAliasExpansion;

    internal static void ValidateSequenceItemStyle(YamlSequenceItemStyle value, string paramName)
    {
        if (value is not (YamlSequenceItemStyle.Default or YamlSequenceItemStyle.Expanded or YamlSequenceItemStyle.Compact))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The YAML sequence item style is not valid.");
        }
    }
}
