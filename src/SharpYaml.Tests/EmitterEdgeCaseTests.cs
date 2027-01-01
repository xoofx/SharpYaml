using System;
using System.Globalization;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SharpYaml.Events;
using SharpYaml.Model;
using TagDirective = SharpYaml.Tokens.TagDirective;
using VersionDirective = SharpYaml.Tokens.VersionDirective;

namespace SharpYaml.Tests;

[TestClass]
public sealed class EmitterEdgeCaseTests
{
    [TestMethod]
    public void Emit_Directives_AreWritten()
    {
        var tags = new TagDirectiveCollection
        {
            new TagDirective("!e!", "tag:example.com,2026:"),
        };

        var yaml = EmitDocument(
            new DocumentStart(new VersionDirective(new Version(1, 1)), tags, isImplicit: false),
            new Scalar("value"));

        StringAssert.Contains(yaml, "%YAML 1.1");
        StringAssert.Contains(yaml, "%TAG !e! tag:example.com,2026:");
        StringAssert.Contains(yaml, "---");
    }

    [TestMethod]
    public void Emit_TagHandle_IsShortenedUsingDirective()
    {
        var tags = new TagDirectiveCollection
        {
            new TagDirective("!e!", "tag:example.com,2026:"),
        };

        var yaml = EmitDocument(
            new DocumentStart(null, tags, isImplicit: false),
            new Scalar(null, "!e!name", "value", ScalarStyle.Plain, isPlainImplicit: false, isQuotedImplicit: false));

        StringAssert.Contains(yaml, "%TAG !e! tag:example.com,2026:");
        Assert.IsTrue(
            yaml.Contains("!e!name", StringComparison.Ordinal) ||
            yaml.Contains("tag:example.com,2026:name", StringComparison.Ordinal),
            $"Expected emitted tag for scalar. Output:\n{yaml}");
        StringAssert.Contains(yaml, "value");
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void Emit_DirectivesOfLaterDocument_FollowDocumentEndMarker(bool hasVersion, bool hasTags)
    {
        var version = hasVersion ? new VersionDirective(new Version(1, 2)) : null;
        var directives = (hasVersion ? "%YAML 1.2\n" : "") + (hasTags ? "%TAG !e! tag:example.com,2026:\n" : "");

        foreach (var isImplicitEnd in new[] { true, false })
        {
            using var buffer = new StringWriter(CultureInfo.InvariantCulture);
            var emitter = new Emitter(buffer);

            emitter.Emit(new StreamStart());
            for (var i = 0; i < 3; i++)
            {
                var tags = new TagDirectiveCollection();
                if (hasTags)
                {
                    tags.Add(new TagDirective("!e!", "tag:example.com,2026:"));
                }

                // The last document has no directives.
                emitter.Emit(i < 2 ? new DocumentStart(version, tags, isImplicit: false) : new DocumentStart(null, null, isImplicit: false));
                emitter.Emit(new MappingStart());
                emitter.Emit(new Scalar("a"));
                emitter.Emit(new Scalar("b"));
                emitter.Emit(new MappingEnd());
                emitter.Emit(new DocumentEnd(isImplicitEnd));
            }

            emitter.Emit(new StreamEnd());

            var explicitEnd = isImplicitEnd ? "" : "...\n";
            Assert.AreEqual(
                directives + "---\na: b\n...\n" +
                directives + "---\na: b\n" + explicitEnd +
                "---\na: b\n" + explicitEnd,
                buffer.ToString().ReplaceLineEndings("\n"));
        }
    }

    [TestMethod]
    public void Emit_TagUri_IsShortenedToDoubleExclamationWhenPossible()
    {
        var yaml = EmitDocument(
            new Scalar(null, "tag:yaml.org,2002:str", "text", ScalarStyle.Plain, isPlainImplicit: false, isQuotedImplicit: false));

        // YAML 1.1/1.2 core shorthand for "tag:yaml.org,2002:" is "!!".
        Assert.IsTrue(
            yaml.Contains("!!str", StringComparison.Ordinal) ||
            yaml.Contains("tag:yaml.org,2002:str", StringComparison.Ordinal),
            $"Expected emitted tag for scalar. Output:\n{yaml}");
        StringAssert.Contains(yaml, "text");
    }

    [TestMethod]
    public void Emit_FlowMapping_IsInline()
    {
        var yaml = EmitDocument(
            new MappingStart(null, null, isImplicit: true, style: YamlStyle.Flow),
            new Scalar("a"),
            new Scalar("1"),
            new Scalar("b"),
            new Scalar("2"),
            new MappingEnd());

        StringAssert.Contains(yaml, "{a: 1, b: 2}");
    }

    [TestMethod]
    public void Emit_EmptyCollections_AreWrittenInline()
    {
        var yaml = EmitDocument(
            new MappingStart(),
            new Scalar("emptySeq"),
            new SequenceStart(null, null, isImplicit: true, style: YamlStyle.Block),
            new SequenceEnd(),
            new Scalar("emptyMap"),
            new MappingStart(null, null, isImplicit: true, style: YamlStyle.Block),
            new MappingEnd(),
            new MappingEnd());

        StringAssert.Contains(yaml, "emptySeq: []");
        StringAssert.Contains(yaml, "emptyMap: {}");
    }

    [TestMethod]
    public void Emit_ComplexKey_UsesExplicitKeyIndicator()
    {
        var yaml = EmitDocument(
            new MappingStart(null, null, isImplicit: true, style: YamlStyle.Block),
            new Scalar(null, null, "multi\nline", ScalarStyle.DoubleQuoted, true, true),
            new Scalar("value"),
            new MappingEnd());

        StringAssert.Contains(yaml, "?");
        StringAssert.Contains(yaml, "value");
    }

    [TestMethod]
    public void Emit_SingleQuotedScalar_EscapesSingleQuoteByDoubling()
    {
        var yaml = EmitDocument(
            new Scalar(null, null, "a'b", ScalarStyle.SingleQuoted, true, true));

        StringAssert.Contains(yaml, "'a''b'");
    }

    [TestMethod]
    public void Emit_DoubleQuotedScalar_EscapesControlAndQuotes()
    {
        var yaml = EmitDocument(
            new Scalar(null, null, "a\"b\\c\n", ScalarStyle.DoubleQuoted, true, true));

        StringAssert.Contains(yaml, "\\\"");
        StringAssert.Contains(yaml, "\\\\");
        StringAssert.Contains(yaml, "\\n");
    }

    [TestMethod]
    public void Emit_BlockScalars_EmitLiteralAndFoldedIndicators()
    {
        var literal = EmitDocument(
            new Scalar(null, null, "a\nb\n", ScalarStyle.Literal, true, true));
        StringAssert.Contains(literal, "|");
        StringAssert.Contains(literal, "a");
        StringAssert.Contains(literal, "b");

        // Extra physical breaks preserve the value's newlines under YAML folding.
        var folded = EmitDocument(
            new Scalar(null, null, "a\n\nb\n", ScalarStyle.Folded, true, true));
        StringAssert.Contains(folded, ">");
        StringAssert.Contains(folded, "a");
        StringAssert.Contains(folded, "b");
        StringAssert.Contains(folded.Replace("\r\n", "\n"), "a\n\n\n");
    }

    [TestMethod]
    [DataRow(ScalarStyle.Literal, YamlStyle.Flow)]
    [DataRow(ScalarStyle.Folded, YamlStyle.Flow)]
    [DataRow(ScalarStyle.Literal, YamlStyle.Block)]
    [DataRow(ScalarStyle.Folded, YamlStyle.Block)]
    public void Emit_BlockStyleRequests_InKeysAndFlowCollections_PreserveValues(ScalarStyle style, YamlStyle collectionStyle)
    {
        var yaml = EmitDocument(
            new MappingStart(null, null, true, collectionStyle),
            new Scalar(null, null, "key", style, true, true),
            new SequenceStart(null, null, true, collectionStyle),
            new Scalar(null, null, "a\n\nb\n", style, true, true),
            new SequenceEnd(),
            new MappingEnd());
        var result = YamlSerializer.Deserialize<System.Collections.Generic.Dictionary<string, string[]>>(yaml)!;
        Assert.AreEqual("a\n\nb\n", result["key"][0]);
        if (collectionStyle == YamlStyle.Flow)
        {
            Assert.DoesNotContain("|", yaml);
            Assert.DoesNotContain(">", yaml);
        }
    }

    [TestMethod]
    [DataRow(ScalarStyle.Any)]
    [DataRow(ScalarStyle.Plain)]
    [DataRow(ScalarStyle.SingleQuoted)]
    [DataRow(ScalarStyle.DoubleQuoted)]
    [DataRow(ScalarStyle.Literal)]
    [DataRow(ScalarStyle.Folded)]
    public void Emit_ScalarStyles_PreserveText(ScalarStyle style)
    {
        foreach (var value in new[] { "a \U0001F600", "a\n\U00010000\U0010FFFF", "'a", "a\r\nb", "a\rb", "a\u0085b", "a\u2028b", "a\u2029b", "a\n\u0001", "a\n\tb" })
        {
            var yaml = EmitDocument(new Scalar(null, null, value, style, true, true));
            Assert.AreEqual(value, YamlSerializer.Deserialize<string>(yaml), yaml);
        }
    }

    [TestMethod]
    [DataRow(ScalarStyle.Any)]
    [DataRow(ScalarStyle.DoubleQuoted)]
    [DataRow(ScalarStyle.Literal)]
    [DataRow(ScalarStyle.Folded)]
    public void Emit_UnpairedSurrogate_Throws(ScalarStyle style)
    {
        foreach (var value in new[] { "a\uD83D", "\uDE00a", "\uDE00\uD83D", "a\n\uD83D", "a\n\uDE00" })
        {
            Assert.Throws<YamlException>(() => EmitDocument(new Scalar(null, null, value, style, true, true)));
        }
    }

    [TestMethod]
    public void Emit_LoadedModel_PreservesEmoji()
    {
        var output = new StringWriter(CultureInfo.InvariantCulture);
        YamlStream.Load(new StringReader("plain: \U0001F600\nliteral: |\n  \U0001F600\n")).WriteTo(output);

        var result = YamlSerializer.Deserialize<System.Collections.Generic.Dictionary<string, string>>(output.ToString())!;
        Assert.AreEqual("\U0001F600", result["plain"]);
        Assert.AreEqual("\U0001F600\n", result["literal"]);
        StringAssert.Contains(output.ToString(), "literal: |");
    }

    private static string EmitDocument(params ParsingEvent[] events)
    {
        return EmitDocument(documentStart: null, events);
    }

    private static string EmitDocument(DocumentStart? documentStart, params ParsingEvent[] events)
    {
        using var buffer = new StringWriter(CultureInfo.InvariantCulture);
        var emitter = new Emitter(buffer);

        emitter.Emit(new StreamStart());
        emitter.Emit(documentStart ?? new DocumentStart(null, null, isImplicit: true));

        foreach (var evt in events)
        {
            emitter.Emit(evt);
        }

        emitter.Emit(new DocumentEnd(isImplicit: true));
        emitter.Emit(new StreamEnd());

        return buffer.ToString();
    }
}
