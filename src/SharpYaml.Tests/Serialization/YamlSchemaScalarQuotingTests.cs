#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SharpYaml.Tests.Serialization;

[TestClass]
public sealed class YamlSchemaScalarQuotingTests
{
    private static readonly YamlSerializerOptions ExtendedOptions = new() { UseSchema = true, Schema = YamlSchemaKind.Extended };

    [TestMethod]
    [DataRow("y")]
    [DataRow("Y")]
    [DataRow("yes")]
    [DataRow("Yes")]
    [DataRow("YES")]
    [DataRow("on")]
    [DataRow("On")]
    [DataRow("ON")]
    [DataRow("n")]
    [DataRow("N")]
    [DataRow("no")]
    [DataRow("No")]
    [DataRow("NO")]
    [DataRow("off")]
    [DataRow("Off")]
    [DataRow("OFF")]
    [DataRow("2001-12-14")]
    public void ExtendedSchema_QuotesAStringItReadsAsABooleanOrATimestamp(string text)
    {
        var yaml = YamlSerializer.Serialize(new TextMembers { Text = text, Untyped = text }, ExtendedOptions);

        StringAssert.Contains(yaml, $"Text: \"{text}\"");
        StringAssert.Contains(yaml, $"Untyped: \"{text}\"");
        var roundTrip = YamlSerializer.Deserialize<TextMembers>(yaml, ExtendedOptions)!;
        Assert.AreEqual(text, roundTrip.Text);
        Assert.AreEqual(text, roundTrip.Untyped);
    }

    [TestMethod]
    [DataRow('y')]
    [DataRow('Y')]
    [DataRow('n')]
    [DataRow('N')]
    public void ExtendedSchema_QuotesACharItReadsAsABoolean(char value)
    {
        var yaml = YamlSerializer.Serialize(new CharMembers { Value = value, Untyped = value }, ExtendedOptions);

        StringAssert.Contains(yaml, $"Value: \"{value}\"");
        var roundTrip = YamlSerializer.Deserialize<CharMembers>(yaml, ExtendedOptions)!;
        Assert.AreEqual(value, roundTrip.Value);
        Assert.AreEqual(value.ToString(), roundTrip.Untyped);
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("nope")]
    [DataRow("yesterday")]
    [DataRow("often")]
    [DataRow("true1")]
    [DataRow("o")]
    [DataRow("2001-12")]
    [DataRow("yes no")]
    public void ExtendedSchema_LeavesOtherTextPlain(string text)
    {
        var yaml = YamlSerializer.Serialize(new TextMembers { Text = text, Untyped = text }, ExtendedOptions);

        StringAssert.Contains(yaml, $"Untyped: {text}");
        Assert.AreEqual(text, YamlSerializer.Deserialize<TextMembers>(yaml, ExtendedOptions)!.Untyped);
    }

    [TestMethod]
    [DataRow(YamlSchemaKind.Core, true)]
    [DataRow(YamlSchemaKind.Json, true)]
    [DataRow(YamlSchemaKind.Failsafe, true)]
    [DataRow(YamlSchemaKind.Core, false)]
    [DataRow(YamlSchemaKind.Extended, false)]
    public void OtherResolutions_LeaveExtendedSpellingsPlain(YamlSchemaKind schema, bool useSchema)
    {
        var options = new YamlSerializerOptions { UseSchema = useSchema, Schema = schema };
        foreach (var text in new[] { "y", "yes", "On", "OFF", "2001-12-14" })
        {
            var yaml = YamlSerializer.Serialize(new TextMembers { Text = text, Untyped = text }, options);

            StringAssert.Contains(yaml, $"Text: {text}");
            StringAssert.Contains(yaml, $"Untyped: {text}");
            Assert.AreEqual(text, YamlSerializer.Deserialize<TextMembers>(yaml, options)!.Untyped);
        }
    }

    [TestMethod]
    public void ExtendedSchema_HonorsDisabledAmbiguousScalarQuoting()
    {
        var options = new YamlSerializerOptions
        {
            UseSchema = true,
            Schema = YamlSchemaKind.Extended,
            ScalarStylePreferences = new YamlScalarStylePreferences { PreferQuotedForAmbiguousScalars = false },
        };

        var yaml = YamlSerializer.Serialize(new TextMembers { Text = "yes", Untyped = "yes" }, options);

        StringAssert.Contains(yaml, "Text: yes");
        StringAssert.Contains(yaml, "Untyped: yes");
    }

    [TestMethod]
    [DataRow(YamlSchemaKind.Core)]
    [DataRow(YamlSchemaKind.Json)]
    [DataRow(YamlSchemaKind.Failsafe)]
    [DataRow(YamlSchemaKind.Extended)]
    public void EverySchema_RoundTripsShortAsciiTextUnderAnObjectMember(YamlSchemaKind schema)
    {
        // Every text of one or two printable ASCII characters, with the words the schemas resolve: the writer must
        // quote each one the selected schema reads as something other than a string.
        var options = new YamlSerializerOptions { UseSchema = true, Schema = schema };
        var texts = new List<string>
        {
            "null", "Null", "NULL", "true", "True", "TRUE", "false", "False", "FALSE", "yes", "Yes", "YES", "off", "Off", "OFF",
            ".inf", "-.Inf", "+.INF", ".nan", ".NaN", "0x1F", "0o17", "0b11", "017", "1_000", "1e3", "-1.5", "+12", "._5",
            "2001-12-14", "2001-12-14T21", "12345678901234567890123",
        };
        for (var first = ' '; first <= '~'; first++)
        {
            texts.Add(first.ToString());
            for (var second = ' '; second <= '~'; second++)
            {
                texts.Add(string.Concat(first.ToString(), second.ToString()));
            }
        }

        foreach (var text in texts)
        {
            var yaml = YamlSerializer.Serialize(new UntypedMembers { Untyped = text, UntypedChar = text[0] }, options);
            var roundTrip = YamlSerializer.Deserialize<UntypedMembers>(yaml, options)!;

            Assert.AreEqual(text, roundTrip.Untyped, yaml);
            Assert.AreEqual(text[0].ToString(), roundTrip.UntypedChar, yaml);
        }
    }

    private sealed class TextMembers
    {
        public string Text { get; set; } = string.Empty;

        public object Untyped { get; set; } = string.Empty;
    }

    private sealed class CharMembers
    {
        public char Value { get; set; }

        public object Untyped { get; set; } = string.Empty;
    }

    private sealed class UntypedMembers
    {
        public object Untyped { get; set; } = string.Empty;

        public object UntypedChar { get; set; } = string.Empty;
    }
}
