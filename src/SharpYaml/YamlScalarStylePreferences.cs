// // Copyright (c) Alexandre Mutel. All rights reserved.
// // Licensed under the MIT license.
// // See LICENSE.txt file in the project root for full license information.

using System;

namespace SharpYaml;

/// <summary>
/// Provides high-level preferences for scalar style emission.
/// </summary>
public sealed class YamlScalarStylePreferences
{
    /// <summary>
    /// Gets or sets a value indicating whether plain style should be preferred when possible.
    /// </summary>
    public bool PreferPlainStyle { get; init; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether quoted style should be preferred for ambiguous scalars.
    /// </summary>
    public bool PreferQuotedForAmbiguousScalars { get; init; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether a colon lets a mapping key stay plain, as in <c>group:name: value</c>,
    /// when each of its colons is followed by a character other than whitespace.
    /// </summary>
    /// <remarks>
    /// YAML 1.2 reads such a key as plain text. The default, <see langword="false"/>, quotes every key that contains a
    /// colon. The option only lifts the colon rule for keys written with
    /// <see cref="Serialization.YamlWriter.WritePropertyName(string)"/>: a key with a colon at its end or before
    /// whitespace, or with another character that needs quotes, is still quoted, and explicit <c>?</c> keys and
    /// values are written as before.
    /// </remarks>
    public bool AllowColonInPlainKeys { get; init; }

    /// <summary>
    /// Gets or sets the scalar style used for multiline string values written via
    /// <see cref="Serialization.YamlWriter.WriteString(string?)"/> (the default path for every <see cref="string"/>
    /// property/field during normal serialization).
    /// </summary>
    /// <remarks>
    /// Only <see cref="ScalarStyle.Any"/> (the default; multiline strings are double-quoted with <c>\n</c>
    /// escapes, matching prior behavior), <see cref="ScalarStyle.Literal"/>, and <see cref="ScalarStyle.Folded"/>
    /// are supported here. This setting has no effect on single-line strings, on scalars written via
    /// <see cref="Serialization.YamlWriter.WriteScalar(string?)"/>, or on an explicit style requested through
    /// <see cref="Serialization.YamlWriter.WriteScalar(string?, ScalarStyle)"/> from a custom converter, which
    /// always takes precedence.
    /// Both block styles preserve the string value, including trailing LF newlines. Folded style inserts
    /// extra physical breaks where needed to counteract YAML folding. Unsafe block content (including CR
    /// and CRLF line endings) falls back to double quotes and escapes rather than normalizing the value.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Value is not <see cref="ScalarStyle.Any"/>, <see cref="ScalarStyle.Literal"/>, or <see cref="ScalarStyle.Folded"/>.</exception>
    public ScalarStyle MultilineStringStyle
    {
        get;
        init
        {
            if (value is not (ScalarStyle.Any or ScalarStyle.Literal or ScalarStyle.Folded))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    $"{nameof(MultilineStringStyle)} must be {ScalarStyle.Any}, {ScalarStyle.Literal}, or {ScalarStyle.Folded}."
                );
            }

            field = value;
        }
    } = ScalarStyle.Any;
}

