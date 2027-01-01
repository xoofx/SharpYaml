---
title: Converters
---

Converters allow custom serialization/deserialization for specific CLR types.

## Registration methods

SharpYaml supports three ways to register converters, evaluated in this priority order:

1. **Member-level attribute** — highest priority, applies to a single property or field
2. **Options-level** — applies globally to all types the converter can handle
3. **Type-level attribute** — lowest priority of the three explicit registrations

If none of these match, SharpYaml falls through to built-in converters (primitives, collections, enums, etc.) and finally to the reflection-based object converter.

### Options-level registration

Register converters globally via [`YamlSerializerOptions.Converters`](xref:SharpYaml.YamlSerializerOptions.Converters). Converters are evaluated in order and take precedence over built-in converters:

```csharp
var options = new YamlSerializerOptions
{
    Converters =
    [
        new IPAddressConverter(),
        new TemperatureConverterFactory(),
    ],
};
```

### Nullable value types

An options-level converter registered for a value type `T`, such as `YamlConverter<Guid>`,
also applies to non-null values of `T?`. You do not need to register a second converter
just to use nullable members or collection/dictionary values. This applies to reflection
serialization and to runtime converters supplied through `YamlSerializerOptions.Converters`
when using a source-generated context.

Options converter lookup first searches the complete converter list for a match to the requested type.
Only if no converter accepts `T?` does it search for a non-factory converter accepting `T`.
Consequently, an explicit `YamlConverter<T?>` takes precedence over a `YamlConverter<T>`
regardless of their registration order; within each search, the first match wins.

When using the underlying-type fallback, SharpYaml reads and writes YAML null directly,
without calling the `T` converter. For non-null reads, non-generic `YamlConverter`
implementations receive `typeof(T)`, not `typeof(T?)`. When options converter lookup
selects an explicitly registered `T?` converter, that converter retains its own
null-handling behavior.

Factories do not participate in this automatic fallback. To handle nullable types in a
factory, make `CanConvert` accept `typeof(T?)` and return a converter that also accepts
that nullable type. The factory receives the originally requested type unchanged.

### Type-level attribute

Apply [`YamlConverterAttribute`](xref:SharpYaml.Serialization.YamlConverterAttribute) to a type to associate a converter with all instances of that type:

```csharp
[YamlConverter(typeof(TemperatureConverter))]
public readonly struct Temperature
{
    public double Value { get; init; }
    public string Unit { get; init; }
}
```

### Member-level attribute

Apply [`YamlConverterAttribute`](xref:SharpYaml.Serialization.YamlConverterAttribute) to a property or field to override the converter for that specific member:

```csharp
public sealed class Config
{
    [YamlConverter(typeof(HexIntConverter))]
    public int Color { get; set; }

    // Uses the default int converter
    public int Count { get; set; }
}
```

### Converter instances are shared

A converter is resolved once for a [`YamlSerializerOptions`](xref:SharpYaml.YamlSerializerOptions) instance and then used by every call made with those options, possibly from several threads at the same time. This holds for the converters of `YamlSerializerOptions.Converters`, for the converter a [`YamlConverterFactory`](xref:SharpYaml.Serialization.YamlConverterFactory) creates for a type, and for the converter created from a type-level `[YamlConverter]` attribute.

Keep converters stateless, or make their state thread-safe: the state of one document belongs in local variables of `Read` and `Write`, not in fields of the converter.

## Converter shape

Converters extend [`YamlConverter<T>`](xref:SharpYaml.Serialization.YamlConverter`1) and operate on [`YamlReader`](xref:SharpYaml.Serialization.YamlReader) and [`YamlWriter`](xref:SharpYaml.Serialization.YamlWriter):

```csharp
public sealed class TemperatureConverter : YamlConverter<Temperature>
{
    public override Temperature Read(YamlReader reader)
    {
        var text = reader.ScalarValue!;
        reader.Read();

        var unit = text[^1..];
        var value = double.Parse(text[..^1], CultureInfo.InvariantCulture);
        return new Temperature { Value = value, Unit = unit };
    }

    public override void Write(YamlWriter writer, Temperature value)
        => writer.WriteScalar($"{value.Value.ToString("G", CultureInfo.InvariantCulture)}{value.Unit}");
}
```

An exception thrown from `Read`, such as the `FormatException` of `double.Parse` above, reaches the caller of
`YamlSerializer.Deserialize` as a [`YamlException`](xref:SharpYaml.YamlException) that wraps it. See [Errors and diagnostics](error-handling.md#exceptions-thrown-by-converters).

### Rejecting a value

A converter that finds a value invalid should throw [`reader.CreateException(message)`](xref:SharpYaml.Serialization.YamlReader.CreateException(System.String))
before it consumes any of the value. The exception carries the source name and the location of the current token, and
because nothing was consumed the serializer can skip the value and report it when
[`InvalidValueHandling`](error-handling.md#invalid-values) is `FailAtEnd` or `Skip`, wherever the value sits: a member,
a constructor argument, a collection element or a dictionary value. An exception thrown after `reader.Read()`, or an
exception of another type, always ends the call.

```csharp
public override Temperature Read(YamlReader reader)
{
    if (reader.TokenType != YamlTokenType.Scalar)
    {
        throw YamlThrowHelper.ThrowExpectedScalar(reader);
    }

    var text = reader.ScalarValue!;
    if (text.Length < 2 || !double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
    {
        throw reader.CreateException($"'{text}' is not a temperature such as '21.5C'.");
    }

    reader.Read();
    return new Temperature { Value = value, Unit = text[^1..] };
}
```

## Converter factories

For open generic types or families of types, extend [`YamlConverterFactory`](xref:SharpYaml.Serialization.YamlConverterFactory):

```csharp
public sealed class NullableConverterFactory : YamlConverterFactory
{
    public override bool CanConvert(Type typeToConvert)
        => Nullable.GetUnderlyingType(typeToConvert) is not null;

    public override YamlConverter CreateConverter(Type typeToConvert, YamlSerializerOptions options)
    {
        var innerType = Nullable.GetUnderlyingType(typeToConvert)!;
        var converterType = typeof(NullableConverter<>).MakeGenericType(innerType);
        return (YamlConverter)Activator.CreateInstance(converterType)!;
    }
}
```

Register factories the same way as regular converters:

```csharp
var options = new YamlSerializerOptions
{
    Converters = [new NullableConverterFactory()],
};
```

## Reader and writer basics

- [`YamlReader`](xref:SharpYaml.Serialization.YamlReader) is positioned on a token; converters must consume the current value and advance the reader.
- [`YamlWriter`](xref:SharpYaml.Serialization.YamlWriter) writes YAML in a streaming manner; converters should write a complete value (scalar/sequence/mapping).

For most custom scenarios, prefer writing scalars (`writer.WriteScalar(...)`) unless you need to emit complex YAML structures.

### Reading a scalar without its string

[`YamlReader.ScalarValue`](xref:SharpYaml.Serialization.YamlReader.ScalarValue) returns the current scalar as a `string`. A converter that parses the scalar into something else, such as a number or a date, can read [`YamlReader.ScalarValueSpan`](xref:SharpYaml.Serialization.YamlReader.ScalarValueSpan) instead, which gives the same characters without creating a string for them:

```csharp
public sealed class PercentConverter : YamlConverter<Percent>
{
    public override Percent Read(YamlReader reader)
    {
        // "42%" -> 0.42; no string is allocated for the scalar.
        var text = reader.ScalarValueSpan;
        if (text.Length < 2 || text[^1] != '%' || !double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            throw reader.CreateException("Expected a percentage such as '42%'.");
        }

        reader.Read();
        return new Percent(value / 100);
    }

    public override void Write(YamlWriter writer, Percent value)
        => writer.WriteScalar((value.Ratio * 100).ToString("R", CultureInfo.InvariantCulture) + "%");
}
```

The span is only valid until the reader advances: parse it, or copy what you keep, before calling `reader.Read()`.

### Requesting a scalar style

Use `WriteScalar(value, ScalarStyle)` to select a presentation style in a custom converter:

```csharp
using SharpYaml;
using SharpYaml.Serialization;

public sealed class LiteralStringConverter : YamlConverter<string>
{
    public override string? Read(YamlReader reader)
    {
        var value = reader.ScalarValue;
        reader.Read();
        return value;
    }

    public override void Write(YamlWriter writer, string? value)
        => writer.WriteScalar(value, ScalarStyle.Literal);
}
```

The available styles are `Any` (the usual `WriteScalar` behavior), `Plain`, `SingleQuoted`,
`DoubleQuoted`, `Literal` (`|`), and `Folded` (`>`). This overload writes **values**, not keys;
use `WritePropertyName` for mapping keys. A null value always writes plain `null`, regardless
of the requested style. An undefined enum value throws `ArgumentOutOfRangeException`, even
when the value is null.

Style requests preserve the scalar text rather than forcing an unsafe representation:

- Plain text that needs quoting falls back to double quotes. Plain style still allows YAML
  type resolution: for example, `"true"` written plain is a boolean to an untyped reader.
- Single quotes are doubled within single-quoted scalars. Control characters and line breaks
  use double quotes and escapes instead.
- Block styles preserve LF newlines and choose strip (`-`), clip, or keep (`+`) chomping to
  preserve trailing newlines. Folded style inserts extra blank lines where needed: `"a\nb"`
  becomes `>-` with an empty physical line between `a` and `b`.
- Block styles fall back to double quotes for unsafe characters and non-LF line breaks
  (including CRLF), avoiding YAML newline normalization. An ambiguous initial indentation
  also falls back when its required indicator cannot fit YAML's single-digit range, 1–9.

Text must contain valid Unicode. Unpaired UTF-16 surrogates throw `ArgumentException` rather
than producing invalid YAML; valid surrogate pairs (such as emoji) are preserved. As with
other streaming write failures, output may already have been written when an exception occurs.

An explicit style takes precedence over the global
[`MultilineStringStyle`](overview.md#multiline-string-style) preference. The low-level
`Emitter` also supports scalar style requests and uses quoted styles where block scalars
are not legal, such as flow collections and simple keys. It falls back to double quotes for
unsafe characters and non-LF line breaks too. The emitter rejects unpaired UTF-16 surrogates
with `YamlException` in every scalar style.

## Precedence summary

| Source | Scope | Priority |
| --- | --- | --- |
| `[YamlConverter]` on member | Single property/field | Highest |
| `YamlSerializerOptions.Converters` | All matching types | High |
| `[YamlConverter]` on type | All instances of type | Medium |
| Built-in converters | Primitives, collections, enums, etc. | Low |
| `IParsable<T>` fallback (.NET 7+) | Types implementing `IParsable<T>` | Lower |
| Object converter | Any remaining type | Lowest |
