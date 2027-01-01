using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SharpYaml.Events;
using SharpYaml.Model;
using YamlStream = SharpYaml.Model.YamlStream;

namespace SharpYaml.Tests
{
        [TestClass]
    public class YamlNodeTest
    {
        [TestMethod]
        public void FormattingPreservesDocumentTagDirectivesForLaterWrites()
        {
            const string directive = "%TAG !e! tag:example.com,2026:";
            var stream = YamlStream.Load(new StringReader(directive + "\n---\na: !e!test abc"));
            var start = stream[0].DocumentStart;

            var formatted = stream.ToString();
            using var writer = new StringWriter();
            stream.WriteTo(writer);

            var yaml = writer.ToString();
            StringAssert.Contains(yaml, directive);
            StringAssert.Contains(yaml, "a: !e!test abc");
            Assert.AreSame(start, stream[0].DocumentStart);
            Assert.AreEqual("tag:example.com,2026:", start.Tags["!e!"].Prefix);
            Assert.AreEqual(formatted, stream.ToString());
            AssertTaggedValue(yaml);
        }

        [TestMethod]
        public void SuppressingDocumentTagsWritesVerbatimTags()
        {
            var stream = YamlStream.Load(new StringReader("%TAG !e! tag:example.com,2026:\n---\na: !e!test abc"));
            using var writer = new StringWriter();
            stream.WriteTo(writer, suppressDocumentTags: true);

            var yaml = writer.ToString();
            Assert.DoesNotContain("%TAG", yaml);
            StringAssert.Contains(yaml, "a: !<tag:example.com,2026:test> abc");
            Assert.AreEqual(yaml.Trim(), stream.ToString());
            AssertTaggedValue(yaml);
        }

        private static void AssertTaggedValue(string yaml)
        {
            var stream = YamlStream.Load(new StringReader(yaml));
            var value = (YamlValue)((YamlMapping)stream[0].Contents)["a"];
            Assert.AreEqual("tag:example.com,2026:test", value.Tag);
            Assert.AreEqual("abc", value.Scalar.Value);
        }

        [TestMethod]
        public void ReadYamlReference()
        {
            var file = System.Reflection.Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("SharpYaml.Tests.files.YamlReferenceCard.yaml");

            var fileStream = new StreamReader(file);
            var stream = YamlStream.Load(fileStream);

            var collectionIndicators = ((YamlMapping)((YamlMapping)stream[0].Contents)["Collection indicators"]);

            var firstCollectionIndicator = collectionIndicators.Keys.First();

            Assert.AreEqual("? ", firstCollectionIndicator.ToObject<string>());

            var firstCollectionIndicatorValue = collectionIndicators[firstCollectionIndicator];

            collectionIndicators[0] = new KeyValuePair<YamlElement, YamlElement>(
                new YamlValue(":-)"),
                firstCollectionIndicatorValue
            );

            var serialized = new StringBuilder();

            stream.WriteTo(new StringWriter(serialized));

            stream = YamlStream.Load(new StringReader(serialized.ToString()));

            collectionIndicators = ((YamlMapping)((YamlMapping)stream[0].Contents)["Collection indicators"]);

            firstCollectionIndicator = collectionIndicators.Keys.First();

            Assert.AreEqual(":-)", firstCollectionIndicator.ToObject<string>());
        }

        [TestMethod]
        public void YamlValue()
        {
            var file = System.Reflection.Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("SharpYaml.Tests.files.test6.yaml");

            var fileStream = new StreamReader(file);
            var stream = YamlStream.Load(fileStream);

            var value = ((YamlValue)stream[0].Contents);

            Assert.AreEqual(3.14f, value.ToObject<float>());

            stream[0].Contents = new YamlValue(double.PositiveInfinity);

            var serialized = new StringBuilder();

            stream.WriteTo(new StringWriter(serialized));

            stream = YamlStream.Load(new StringReader(serialized.ToString()));

            value = ((YamlValue)stream[0].Contents);

            Assert.AreEqual(float.PositiveInfinity, value.ToObject<float>());
        }

        [TestMethod]
        public void FromObject()
        {
            var stream = new YamlStream();
            var document = new Model.YamlDocument();
            stream.Add(document);

            var sequence = (YamlSequence)Model.YamlNode.FromObject(new[] { "item 4", "item 5", "item 6" }, expectedType: typeof(string[]));

            sequence.SequenceStart = new SequenceStart(sequence.SequenceStart.Anchor, sequence.SequenceStart.Tag, true, YamlStyle.Flow);

            stream[0].Contents = sequence;

            var serialized = new StringBuilder();

            stream.WriteTo(new StringWriter(serialized), true);

            Assert.AreEqual("[item 4, item 5, item 6]", serialized.ToString().Trim());
        }

        [TestMethod]
        public void DeepClone()
        {
            var file = System.Reflection.Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("SharpYaml.Tests.files.test11.yaml");

            var fileStream = new StreamReader(file);
            var stream = YamlStream.Load(fileStream);

            var serialized = new StringBuilder();
            stream.WriteTo(new StringWriter(serialized), true);

            var clone = (YamlStream)stream.DeepClone();

            ((YamlMapping)((YamlMapping)clone[0].Contents)[2].Value)[new YamlValue("key 2")] = new YamlValue("value 3");

            var serialized2 = new StringBuilder();
            stream.WriteTo(new StringWriter(serialized2), true);

            Assert.AreEqual(serialized.ToString(), serialized2.ToString());

            var serialized3 = new StringBuilder();
            clone.WriteTo(new StringWriter(serialized3), true);

            Assert.AreNotEqual(serialized.ToString(), serialized3.ToString());
        }

        [TestMethod]
        public void MappingStringKey()
        {
            var file = System.Reflection.Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("SharpYaml.Tests.files.test11.yaml");

            var fileStream = new StreamReader(file);
            var stream = YamlStream.Load(fileStream);

            Assert.AreEqual("value 2", ((YamlMapping)((YamlMapping)stream[0].Contents)[2].Value)["key 2"].ToObject<string>());

            ((YamlMapping)((YamlMapping)stream[0].Contents)[2].Value)["key 3"] = new YamlValue("value 3");

            Assert.AreEqual("key 3", ((YamlMapping)((YamlMapping)stream[0].Contents)[2].Value)[2].Key.ToObject<string>());
            Assert.AreEqual("value 3", ((YamlMapping)((YamlMapping)stream[0].Contents)[2].Value)[2].Value.ToObject<string>());
        }


        [TestMethod]
        public void AllowMissingKeyLookup()
        {
            var file = System.Reflection.Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("SharpYaml.Tests.files.test11.yaml");

            var fileStream = new StreamReader(file);
            var stream = YamlStream.Load(fileStream);

            Assert.IsNull(((YamlMapping)stream[0].Contents)["Bla"]);
        }


        [TestMethod]
        public void ToStringTest()
        {
            var file = System.Reflection.Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("SharpYaml.Tests.files.test8.yaml");

            var fileStream = new StreamReader(file);
            var stream = YamlStream.Load(fileStream);

            Assert.AreEqual("[item 1, item 2, item 3]", stream.ToString());
            Assert.AreEqual("[item 1, item 2, item 3]", stream[0].Contents.ToString());
            Assert.AreEqual("item 1", ((YamlSequence)stream[0].Contents)[0].ToString());
        }

        [TestMethod]
        public void StyleTest()
        {
            var file = System.Reflection.Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("SharpYaml.Tests.files.test10.yaml");

            var fileStream = new StreamReader(file);
            var stream = YamlStream.Load(fileStream);

            var seq = (YamlSequence)(YamlContainer)stream[0].Contents;
            Assert.AreEqual(YamlStyle.Block, seq.Style);
            Assert.AreEqual(YamlStyle.Block, ((YamlContainer)seq[2]).Style);
            Assert.AreEqual(YamlStyle.Block, ((YamlContainer)seq[3]).Style);

            seq.Style = YamlStyle.Flow;
            ((YamlContainer)seq[2]).Style = YamlStyle.Flow;
            ((YamlContainer)seq[3]).Style = YamlStyle.Flow;

            var serialized = new StringBuilder();
            stream.WriteTo(new StringWriter(serialized), true);
            Assert.AreEqual(1, serialized.ToString().Split(new[] { "\r\n" }, System.StringSplitOptions.RemoveEmptyEntries).Length);
        }

        [TestMethod]
        public void UnsafeTagTest()
        {
            var file = System.Reflection.Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("SharpYaml.Tests.files.dictionaryExplicit.yaml");

            var fileStream = new StreamReader(file);
            var stream = YamlStream.Load(fileStream);

            var options = new YamlSerializerOptions() { UnsafeAllowDeserializeFromTagTypeName = true };
            var dict = stream[0].Contents.ToObject<object>(options);

            Assert.AreEqual(typeof(Dictionary<string, int>), dict.GetType());
            Assert.AreEqual("!System.Collections.Generic.Dictionary`2[System.String,System.Int32],mscorlib", stream[0].Contents.Tag);

            stream[0].Contents.Tag = "!System.Collections.Generic.Dictionary`2[System.String,System.Double],mscorlib";

            var dict2 = stream[0].Contents.ToObject<object>(options);

            Assert.AreEqual(typeof(Dictionary<string, double>), dict2.GetType());
        }


        [TestMethod]
        public void ScalarStyleTest()
        {
            var file = System.Reflection.Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("SharpYaml.Tests.files.test6.yaml");

            var fileStream = new StreamReader(file);
            var stream = YamlStream.Load(fileStream);

            var value = ((YamlValue)stream[0].Contents);
            Assert.AreEqual(ScalarStyle.DoubleQuoted, value.Style);

            value.Style = ScalarStyle.Plain;

            var serialized = new StringBuilder();
            stream.WriteTo(new StringWriter(serialized), true);
            Assert.IsTrue(serialized.ToString().StartsWith("!!float 3.14"));
        }

        [TestMethod]
        public void IsCanonicalTest()
        {
            var file = System.Reflection.Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("SharpYaml.Tests.files.test6.yaml");

            var fileStream = new StreamReader(file);
            var stream = YamlStream.Load(fileStream);

            var value = ((YamlValue)stream[0].Contents);
            Assert.IsTrue(value.IsCanonical);

            value.IsPlainImplicit = true;
            value.Style = ScalarStyle.Plain;

            var serialized = new StringBuilder();
            stream.WriteTo(new StringWriter(serialized), true);
            Assert.IsTrue(serialized.ToString().StartsWith("3.14"));
        }

        [TestMethod]
        [DataRow("a: 1\n---\nb: 2\n---\nc: 3\n")]
        [DataRow("---\n- 1\n---\n- 2\n")]
        [DataRow("{a: 1}\n---\nplain\n---\n'quoted'\n---\n[b]\n")]
        [DataRow("--- |+\n  text\n\n---\na: 1\n")]
        [DataRow("a: 1\n---\n---\nb: 2\n")]
        [DataRow("a: 1\n...\n---\nb: 2\n...\n")]
        [DataRow("%YAML 1.2\n---\na: 1\n...\n%YAML 1.2\n%TAG !e! tag:example.com,2026:\n---\nb: !e!x 2\n")]
        public void WriteToKeepsEveryDocument(string yaml)
        {
            var stream = YamlStream.Load(new StringReader(yaml));
            var serialized = new StringWriter();

            stream.WriteTo(serialized);
            var reloaded = YamlStream.Load(new StringReader(serialized.ToString()));

            CollectionAssert.AreEqual(
                stream.Select(document => document.Contents.ToString()).ToArray(),
                reloaded.Select(document => document.Contents.ToString()).ToArray());
        }
    }
}



