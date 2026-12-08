---
title: YamlSerializer and options
---

SharpYaml provides a [`JsonSerializer`](xref:System.Text.Json.JsonSerializer)-style serialization API.

## Basic usage

```csharp
using SharpYaml;

var yaml = YamlSerializer.Serialize(new { Name = "Ada" });
var model = YamlSerializer.Deserialize<Person>(yaml);
```

## Streams (UTF-8)

SharpYaml also provides `Stream` overloads (UTF-8) to avoid `StreamReader`/`StreamWriter` boilerplate:

```csharp
using System.IO;
using SharpYaml;

using var stream = File.OpenRead("config.yml");
var config = YamlSerializer.Deserialize<MyConfig>(stream);
```

## Buffer writers (zero-copy)

If you want to avoid `string` allocations when emitting YAML, you can write directly to an `IBufferWriter<char>`:

```csharp
using System.Buffers;
using SharpYaml;

var buffer = new ArrayBufferWriter<char>();
YamlSerializer.Serialize(buffer, new { Name = "Ada" });

var yaml = new string(buffer.WrittenSpan);
```

## Options

[`YamlSerializerOptions`](xref:SharpYaml.YamlSerializerOptions) is immutable and can be cached and reused.

Common options:

- [`PropertyNamingPolicy`](xref:SharpYaml.YamlSerializerOptions.PropertyNamingPolicy) and [`DictionaryKeyPolicy`](xref:SharpYaml.YamlSerializerOptions.DictionaryKeyPolicy) ([`JsonNamingPolicy`](xref:System.Text.Json.JsonNamingPolicy))
- [`WriteIndented`](xref:SharpYaml.YamlSerializerOptions.WriteIndented) and [`IndentSize`](xref:SharpYaml.YamlSerializerOptions.IndentSize)
- [`BlockSequenceMappingStyle`](xref:SharpYaml.YamlSerializerOptions.BlockSequenceMappingStyle) and [`BlockSequenceSequenceStyle`](xref:SharpYaml.YamlSerializerOptions.BlockSequenceSequenceStyle)
- [`DefaultIgnoreCondition`](xref:SharpYaml.YamlSerializerOptions.DefaultIgnoreCondition)
- [`PropertyNameCaseInsensitive`](xref:SharpYaml.YamlSerializerOptions.PropertyNameCaseInsensitive)
- [`PreferredObjectCreationHandling`](xref:SharpYaml.YamlSerializerOptions.PreferredObjectCreationHandling)
- [`ReferenceHandling`](xref:SharpYaml.YamlSerializerOptions.ReferenceHandling) (anchors/aliases)

```csharp
using System.Text.Json;
using SharpYaml;

var options = new YamlSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = YamlIgnoreCondition.WhenWritingNull,
};
```

## Naming policy defaults

By default, [`YamlSerializerOptions.PropertyNamingPolicy`](xref:SharpYaml.YamlSerializerOptions.PropertyNamingPolicy) is `null`, meaning CLR member names are used as-is for YAML mapping keys.
This matches the default behavior of [`JsonSerializer`](xref:System.Text.Json.JsonSerializer) (outside of ASP.NET defaults).

If you want camelCase keys, set `PropertyNamingPolicy = JsonNamingPolicy.CamelCase`.

### References are not source preservation

Aliases are expanded while loading ordinary acyclic values, including scalar aliases and mapping-key
aliases. Use `ReferenceHandling.Preserve` or `PreserveMinimal` to retain shared CLR object identity and
load recursive graphs. Expansion is bounded to prevent excessive work; unknown anchors and recursive
expansion without reference preservation produce `YamlException`.

`MaxAliasExpansion` limits nodes produced by replayed aliases across a deserialization call, including
buffered polymorphic nodes. Its default is 100,000 nodes (`0` selects this default). `MaxDepth` also
applies to expanded graphs. Anchors are scoped to each YAML document and a repeated anchor name binds
the latest node. When a preserved alias is read into a different CLR type, the reader replays a copy
through that type's converter instead of casting the registered object.
Skipped unmapped values are scanned without expanding their aliases, including recursive aliases;
undefined anchor names still produce errors. Anchors recorded while skipping remain available to later values.

`ReferenceHandling` preserves **CLR object identity**, not the original YAML spelling or structure.
In particular, YAML merge keys (`<<: *defaults`) are expanded during deserialization. A mapping
that merges defaults and adds or overrides entries is a distinct object, not an alias of the
defaults mapping. Serializing it writes its resulting entries, even with `Preserve` or
`PreserveMinimal`. Original anchor names, comments, scalar spellings (such as hexadecimal
numbers), and formatting are not retained by object mapping.

For example, in a Docker Compose file, `environment: { <<: *common-environment, EXTRA: value }`
becomes an environment dictionary containing both the defaults and `EXTRA`. Reference handling
cannot infer which entries originally came from a merge.

For an unchanged, lossless round trip, use the [syntax layer](../low-level/syntax-tree.md):

```csharp
using SharpYaml.Syntax;

var tree = YamlSyntaxTree.Parse(File.ReadAllText("compose.yaml"));
File.WriteAllText("compose-copy.yaml", tree.ToFullString());
```

To modify selected source ranges while keeping merges and surrounding comments intact, use
[`YamlSyntaxTree.WithTextChange`](xref:SharpYaml.Syntax.YamlSyntaxTree.WithTextChange(System.Int32,System.Int32,System.String)).

For event-level transformations that retain anchors, aliases, and merge keys but may reformat
the output and discard comments, use the parser and emitter directly. The mutable model layer
is not a lossless alternative: it currently materializes aliases as copies.

### Option reference

| Option | Default | Meaning |
| --- | --- | --- |
| [`PropertyNamingPolicy`](xref:SharpYaml.YamlSerializerOptions.PropertyNamingPolicy) | `null` | Optional renaming for CLR member names. |
| [`DictionaryKeyPolicy`](xref:SharpYaml.YamlSerializerOptions.DictionaryKeyPolicy) | `null` | Optional renaming for dictionary keys during serialization. |
| [`PropertyNameCaseInsensitive`](xref:SharpYaml.YamlSerializerOptions.PropertyNameCaseInsensitive) | `false` | Case-insensitive property matching when reading. |
| [`PreferredObjectCreationHandling`](xref:SharpYaml.YamlSerializerOptions.PreferredObjectCreationHandling) | [`JsonObjectCreationHandling.Replace`](xref:System.Text.Json.Serialization.JsonObjectCreationHandling.Replace) | Controls whether members are replaced or populated during deserialization. |
| [`DefaultIgnoreCondition`](xref:SharpYaml.YamlSerializerOptions.DefaultIgnoreCondition) | [`YamlIgnoreCondition.Never`](xref:SharpYaml.YamlIgnoreCondition.Never) | Skips `null`/default values when writing. |
| [`WriteIndented`](xref:SharpYaml.YamlSerializerOptions.WriteIndented) | `true` | Enables indentation. |
| [`IndentSize`](xref:SharpYaml.YamlSerializerOptions.IndentSize) | `2` | Spaces per indent level when `WriteIndented` is enabled. |
| [`MappingOrder`](xref:SharpYaml.YamlSerializerOptions.MappingOrder) | [`YamlMappingOrderPolicy.Declaration`](xref:SharpYaml.YamlMappingOrderPolicy.Declaration) | Preserves declaration order by default (diff-friendly in code review). |
| [`BlockSequenceMappingStyle`](xref:SharpYaml.YamlSerializerOptions.BlockSequenceMappingStyle) | [`YamlSequenceItemStyle.Compact`](xref:SharpYaml.YamlSequenceItemStyle.Compact) | Writes mappings in block sequences as `- key: value` by default. |
| [`BlockSequenceSequenceStyle`](xref:SharpYaml.YamlSerializerOptions.BlockSequenceSequenceStyle) | [`YamlSequenceItemStyle.Expanded`](xref:SharpYaml.YamlSequenceItemStyle.Expanded) | Controls whether nested sequences in block sequences start on the dash line or the following line. |
| [`Schema`](xref:SharpYaml.YamlSerializerOptions.Schema) | [`YamlSchemaKind.Core`](xref:SharpYaml.YamlSchemaKind.Core) | Controls scalar resolution rules (YAML 1.2). |
| [`DuplicateKeyHandling`](xref:SharpYaml.YamlSerializerOptions.DuplicateKeyHandling) | [`YamlDuplicateKeyHandling.Error`](xref:SharpYaml.YamlDuplicateKeyHandling.Error) | Controls behavior when duplicate keys are encountered, in every schema and with both reflection and source-generated readers. |
| [`ReferenceHandling`](xref:SharpYaml.YamlSerializerOptions.ReferenceHandling) | [`YamlReferenceHandling.None`](xref:SharpYaml.YamlReferenceHandling.None) | Expands acyclic aliases while loading. `Preserve` retains object identity and anchors every reference object when writing; `PreserveMinimal` anchors only shared or cyclic objects. |
| [`MaxAliasExpansion`](xref:SharpYaml.YamlSerializerOptions.MaxAliasExpansion) | `0` (100,000 nodes) | Bounds the work performed while expanding aliases, including nested and buffered copies. |
| [`ScalarStylePreferences`](xref:SharpYaml.YamlSerializerOptions.ScalarStylePreferences) | new | Controls scalar emission styles. |
| [`PolymorphismOptions`](xref:SharpYaml.YamlSerializerOptions.PolymorphismOptions) | new | Controls polymorphism behaviors. |
| [`UnsafeAllowDeserializeFromTagTypeName`](xref:SharpYaml.YamlSerializerOptions.UnsafeAllowDeserializeFromTagTypeName) | `false` | Allows tag-based activation by runtime type name (use only with trusted input). |
| [`TypeInfoResolver`](xref:SharpYaml.YamlSerializerOptions.TypeInfoResolver) | `null` | Provides metadata (generated or custom) for reflection-free serialization. |
| [`SourceName`](xref:SharpYaml.YamlSerializerOptions.SourceName) | `null` | Used for error messages (file/path) when throwing [`YamlException`](xref:SharpYaml.YamlException). |
| [`UnmappedMemberCallback`](xref:SharpYaml.YamlSerializerOptions.UnmappedMemberCallback) | `null` | Invoked for every unknown key while reading. See [Handling unknown members globally](extension-data.md#handling-unknown-members-globally). |
| [`UnmappedMembersFinalizer`](xref:SharpYaml.YamlSerializerOptions.UnmappedMembersFinalizer) | `null` | Invoked once per deserialization call with all unknown keys; may throw to fail the call. |
| [`InvalidValueHandling`](xref:SharpYaml.YamlSerializerOptions.InvalidValueHandling) | [`YamlInvalidValueHandling.FailFast`](xref:SharpYaml.YamlInvalidValueHandling.FailFast) | Controls whether a value a converter rejects fails the call at once, is skipped and fails the call at the end, or is skipped. See [Invalid values](error-handling.md#invalid-values). |
| [`InvalidValueCallback`](xref:SharpYaml.YamlSerializerOptions.InvalidValueCallback) | `null` | Invoked for every skipped value while reading under `FailAtEnd` or `Skip`. |
| [`InvalidValuesFinalizer`](xref:SharpYaml.YamlSerializerOptions.InvalidValuesFinalizer) | `null` | Invoked once per deserialization call with all skipped values; may throw to replace the `FailAtEnd` exception. |

### Block sequence item style

Mappings written as block sequence items use compact style by default:

```yaml
contexts:
  - name: default
    target: localhost
```

Set `BlockSequenceMappingStyle = YamlSequenceItemStyle.Expanded` to emit the first key on the following line instead. Nested sequences can be controlled separately with `BlockSequenceSequenceStyle`, and member-level overrides are available through [`YamlBlockSequenceItemStyleAttribute`](xref:SharpYaml.Serialization.YamlBlockSequenceItemStyleAttribute).

### Multiline string style

By default, multiline strings use double quotes and escaped newlines. To prefer readable
block scalars for string values, set
[`YamlScalarStylePreferences.MultilineStringStyle`](xref:SharpYaml.YamlScalarStylePreferences.MultilineStringStyle):

```csharp
using SharpYaml;

var options = new YamlSerializerOptions
{
    ScalarStylePreferences = new YamlScalarStylePreferences
    {
        MultilineStringStyle = ScalarStyle.Literal,
    },
};

var yaml = YamlSerializer.Serialize(new { Description = "first line\nsecond line\n" }, options);
```

```yaml
Description: |
  first line
  second line
```

Supported preferences are `Any` (default), `Literal`, and `Folded`; other values throw
`ArgumentOutOfRangeException`. The preference applies to `WriteString`, including normal
reflection-based and source-generated string serialization. It does not change mapping
keys, single-line strings, `WriteScalar(value)`, or explicit converter style requests.

Both block styles preserve the string's trailing newlines. Folded style adds physical
blank lines when needed to preserve embedded newlines under YAML's folding rules; it does
not turn newlines in the CLR string into spaces. Characters that cannot safely use block
style, including CR and CRLF line endings, fall back to double quotes and escapes. See
[requesting a scalar style](converters.md#requesting-a-scalar-style) for the full fallback rules.

### Keys with colons

By default, a mapping key that contains a colon is written quoted (`"group:name": value`). Set
[`YamlScalarStylePreferences.AllowColonInPlainKeys`](xref:SharpYaml.YamlScalarStylePreferences.AllowColonInPlainKeys)
(or `AllowColonInPlainKeys` on [`YamlSourceGenerationOptionsAttribute`](xref:SharpYaml.Serialization.YamlSourceGenerationOptionsAttribute))
to let a colon stay in a plain key when YAML reads it back as the same text, that is when each colon is followed by a
character other than whitespace:

```yaml
group:name: value
"group: name": value
"group:": value
```

A key that needs quotes for another reason, such as `a:#b`, is still quoted, and so are values that contain a colon.
Explicit `?` keys are written as before.

## Object creation handling

SharpYaml follows the same default as `System.Text.Json`: member values are replaced unless you opt into population.

```csharp
using System.Text.Json.Serialization;
using SharpYaml;

var options = new YamlSerializerOptions
{
    PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate,
};
```

You can also opt in per type or per member with [`JsonObjectCreationHandlingAttribute`](xref:System.Text.Json.Serialization.JsonObjectCreationHandlingAttribute).

- `Replace` is the default.
- `Populate` reuses existing mutable reference-type members such as child objects, `List<T>`, `IList<T>`, `ICollection<T>`, `Dictionary<TKey, TValue>`, and `IDictionary<TKey, TValue>`.
- Existing dictionary entries act as initial values: the first occurrence of a key in YAML can replace its existing value. `DuplicateKeyHandling` applies only when the key repeats in the YAML mapping, with the same rule for string and non-string keys.
- Dictionary key tracking uses the instance's comparer for `Dictionary<,>`, `SortedDictionary<,>`, `SortedList<,>`, `OrderedDictionary<,>` and, on .NET 8+, `ConcurrentDictionary<,>`. Opaque custom dictionaries that expose no supported comparer retain their own `ContainsKey` checks, so pre-existing keys also count as seen.
- Generated dictionary population reuses generated key and value readers, including nested objects, and supports NativeAOT without creating a built-in converter through reflection.
- Member-level `[JsonObjectCreationHandling(...)]` overrides the type or options default.
- Struct members require a setter for `Populate`. A readonly struct property marked with `Populate` throws at runtime, matching `System.Text.Json`.

## Reflection vs metadata

SharpYaml can resolve serialization metadata in two ways:

1. **Generated metadata** using [`YamlSerializerContext`](xref:SharpYaml.Serialization.YamlSerializerContext) and [`YamlTypeInfo<T>`](xref:SharpYaml.YamlTypeInfo`1) (recommended for NativeAOT).
2. **Reflection fallback** (enabled by default).

If you disable reflection (see below), POCO/object mapping requires metadata via [`YamlTypeInfo<T>`](xref:SharpYaml.YamlTypeInfo`1) or [`YamlSerializerOptions.TypeInfoResolver`](xref:SharpYaml.YamlSerializerOptions.TypeInfoResolver).
Built-in primitives and untyped containers remain supported without reflection.

```csharp
AppContext.SetSwitch("SharpYaml.YamlSerializer.IsReflectionEnabledByDefault", false);
```

## Working with a context

You can use a generated context in three styles:

1. Use the generated [`YamlTypeInfo<T>`](xref:SharpYaml.YamlTypeInfo`1) property (recommended).

```csharp
var yaml = YamlSerializer.Serialize(value, MyYamlContext.Default.MyConfig);
```

2. Use the overloads that accept a context (needed for APIs that take `Type`).

```csharp
var yaml = YamlSerializer.Serialize(value, typeof(MyConfig), MyYamlContext.Default);
```

Prefer the overloads that accept a [`YamlSerializerContext`](xref:SharpYaml.Serialization.YamlSerializerContext) or a [`YamlTypeInfo<T>`](xref:SharpYaml.YamlTypeInfo`1) directly to avoid reflection and reduce configuration overhead.
