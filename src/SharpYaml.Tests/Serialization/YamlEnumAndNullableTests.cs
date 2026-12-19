#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SharpYaml.Tests.Serialization;

[TestClass]
public sealed class YamlEnumAndNullableTests
{
    private enum Color
    {
        Red = 1,
        Green = 2,
    }

    [TestMethod]
    public void Enum_ReadsFromNameOrNumber()
    {
        Assert.AreEqual(Color.Green, YamlSerializer.Deserialize<Color>("green"));
        Assert.AreEqual(Color.Green, YamlSerializer.Deserialize<Color>("2"));
    }

    private enum Presence
    {
        Unknown,
        Null,
        True,
    }

    [Flags]
    private enum Access
    {
        None = 0,
        Read = 1,
        Write = 2,
    }

    private sealed class PresenceMembers
    {
        public Presence Value { get; set; }

        public Presence? NullableValue { get; set; }

        public object? Untyped { get; set; }

        public List<Presence> List { get; set; } = new();

        public Dictionary<Presence, int> Map { get; set; } = new();
    }

    [TestMethod]
    [DataRow(false, YamlSchemaKind.Core)]
    [DataRow(true, YamlSchemaKind.Core)]
    [DataRow(true, YamlSchemaKind.Json)]
    [DataRow(true, YamlSchemaKind.Extended)]
    public void Enum_NamedNull_RoundTrips(bool useSchema, YamlSchemaKind schema)
    {
        var options = new YamlSerializerOptions { UseSchema = useSchema, Schema = schema };
        var value = new PresenceMembers
        {
            Value = Presence.Null,
            NullableValue = Presence.Null,
            Untyped = Presence.Null,
            List = { Presence.Null, Presence.True },
            Map = { [Presence.Null] = 1 },
        };

        var yaml = YamlSerializer.Serialize(value, options);
        var roundTrip = YamlSerializer.Deserialize<PresenceMembers>(yaml, options)!;

        StringAssert.Contains(yaml, "Value: \"Null\"");
        Assert.AreEqual(Presence.Null, roundTrip.Value);
        Assert.AreEqual(Presence.Null, roundTrip.NullableValue);
        Assert.AreEqual("Null", roundTrip.Untyped);
        CollectionAssert.AreEqual(new[] { Presence.Null, Presence.True }, roundTrip.List);
        Assert.AreEqual(1, roundTrip.Map[Presence.Null]);
    }

    [TestMethod]
    public void Enum_NamedNull_RoundTripsAsRoot()
    {
        var yaml = YamlSerializer.Serialize(Presence.Null);

        Assert.AreEqual("\"Null\"\n", yaml);
        Assert.AreEqual(Presence.Null, YamlSerializer.Deserialize<Presence>(yaml));
        Assert.AreEqual(Presence.Null, YamlSerializer.Deserialize<Presence?>(yaml));
        Assert.IsNull(YamlSerializer.Deserialize<Presence?>(YamlSerializer.Serialize((Presence?)null)));
    }

    [TestMethod]
    public void Enum_NamedNull_HonorsDisabledAmbiguousScalarQuoting()
    {
        var options = new YamlSerializerOptions
        {
            ScalarStylePreferences = new YamlScalarStylePreferences { PreferQuotedForAmbiguousScalars = false },
        };

        Assert.AreEqual("Null\n", YamlSerializer.Serialize(Presence.Null, options));
    }

    [TestMethod]
    public void Enum_OtherValues_AreWrittenAsBefore()
    {
        Assert.AreEqual("True\n", YamlSerializer.Serialize(Presence.True));
        Assert.AreEqual("Unknown\n", YamlSerializer.Serialize(Presence.Unknown));
        Assert.AreEqual("42\n", YamlSerializer.Serialize((Presence)42));
        Assert.AreEqual("-1\n", YamlSerializer.Serialize((Presence)(-1)));
        Assert.AreEqual("\"Read, Write\"\n", YamlSerializer.Serialize(Access.Read | Access.Write));

        Assert.AreEqual(Presence.True, YamlSerializer.Deserialize<Presence>("True\n"));
        Assert.AreEqual((Presence)42, YamlSerializer.Deserialize<Presence>("42\n"));
        Assert.AreEqual(Access.Read | Access.Write, YamlSerializer.Deserialize<Access>("\"Read, Write\"\n"));
    }

    [TestMethod]
    public void Enum_InvalidValue_ThrowsYamlExceptionWithContext()
    {
        var options = new YamlSerializerOptions { SourceName = "colors.yaml" };
        var ex = Assert.Throws<YamlException>(() => YamlSerializer.Deserialize<Color>("unknown", options));

        Assert.AreEqual("colors.yaml", ex.SourceName);
        Assert.IsTrue(ex.Start.Index >= 0);
        StringAssert.Contains(ex.Message, "unknown");
    }

    [TestMethod]
    public void Nullable_Primitives_RoundTrip()
    {
        int? value = 123;
        var yaml = YamlSerializer.Serialize(value);
        Assert.AreEqual(123, YamlSerializer.Deserialize<int?>(yaml));

        int? nullValue = null;
        var nullYaml = YamlSerializer.Serialize(nullValue);
        Assert.IsNull(YamlSerializer.Deserialize<int?>(nullYaml));
    }

    [TestMethod]
    public void Nullable_Elements_RoundTripInSequence()
    {
        var yaml = "- 1\n- null\n- 3\n";
        var values = YamlSerializer.Deserialize<int?[]>(yaml);

        Assert.IsNotNull(values);
        CollectionAssert.AreEqual(new int?[] { 1, null, 3 }, values);
    }
}

