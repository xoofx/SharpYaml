using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SharpYaml.Events;
using SharpYaml.Model;
using SharpYaml.Syntax;

namespace SharpYaml.Tests;

[TestClass]
public sealed class YamlVersionDirectiveTests
{
    [TestMethod]
    public void Parse_WithYaml12Directive_ShouldSucceed()
    {
        var yaml = "%YAML 1.2\n---\na: 1\n";

        _ = YamlSyntaxTree.Parse(yaml);
    }

    [TestMethod]
    public void Parse_WithFutureMinorYamlDirective_ShouldSucceed()
    {
        var yaml = "%YAML 1.3\n---\na: 1\n";

        _ = YamlSyntaxTree.Parse(yaml);
    }

    [TestMethod]
    public void Parse_WithUnsupportedMajorYamlDirective_ShouldThrow()
    {
        var yaml = "%YAML 2.0\n---\na: 1\n";

        var ex = Assert.Throws<SemanticErrorException>(() => YamlSyntaxTree.Parse(yaml));
        StringAssert.Contains(ex.Message, "incompatible");
    }

    [TestMethod]
    [DataRow("%YAML 1.1\n%TAG !e! tag:a,2026:\n--- !e!x 1\n--- !e!y 2\n--- !e!z 3\n", "tag:a,2026:x|tag:a,2026:y|tag:a,2026:z")]
    [DataRow("%YAML 1.1\n%TAG !e! tag:a,2026:\n--- !e!x 1\n...\n--- !e!y 2\n", "tag:a,2026:x|tag:a,2026:y")]
    [DataRow("%YAML 1.1\n%TAG !! tag:a,2026:\n--- !!x 1\n--- !!y 2\n", "tag:a,2026:x|tag:yaml.org,2002:y")]
    [DataRow("%YAML 1.1\n%TAG ! tag:a,2026:\n%TAG !u! tag:b,2026:\n--- !x 1\n--- [!y 2, !u!z 3]\n", "tag:a,2026:x|!y|tag:b,2026:z")]
    [DataRow("%YAML 1.1\n%TAG !e! tag:a,2026:\n--- !e!x 1\n...\n%YAML 1.1\n%TAG !e! tag:b,2026:\n--- !e!y 2\n--- !e!z 3\n", "tag:a,2026:x|tag:b,2026:y|tag:b,2026:z")]
    [DataRow("%YAML 1.2\n%TAG !! tag:a,2026:\n--- !!x 1\n--- !!y 2\n", "tag:a,2026:x|tag:yaml.org,2002:y")]
    public void OnlyNamedHandlesCarryOverInYaml11(string yaml, string expectedTags)
    {
        Assert.AreEqual(expectedTags, ReadTags(Parser.CreateParser(new StringReader(yaml))));
        Assert.AreEqual(expectedTags, ReadTags(CreateStreamingParser(yaml)));
    }

    [TestMethod]
    [DataRow("%TAG !e! tag:a,2026:\n--- !e!x 1\n--- !e!y 2\n")]
    [DataRow("%YAML 1.2\n%TAG !e! tag:a,2026:\n--- !e!x 1\n--- !e!y 2\n")]
    [DataRow("%YAML 1.1\n%TAG !e! tag:a,2026:\n--- !e!x 1\n...\n%YAML 1.1\n--- !e!y 2\n")]
    [DataRow("%YAML 1.1\n%TAG !e! tag:a,2026:\n--- !e!x 1\n...\n%TAG !f! tag:b,2026:\n--- !e!y 2\n")]
    [DataRow("%YAML 1.1\n%TAG !e! tag:a,2026:\n--- !e!x 1\n...\n!e!y 2\n")]
    public void TagDirectives_OutOfScope_ShouldThrow(string yaml)
    {
        var ex = Assert.Throws<SemanticErrorException>(() => ReadTags(Parser.CreateParser(new StringReader(yaml))));
        StringAssert.Contains(ex.Message, "undefined tag handle");

        ex = Assert.Throws<SemanticErrorException>(() => ReadTags(CreateStreamingParser(yaml)));
        StringAssert.Contains(ex.Message, "undefined tag handle");
    }

    [TestMethod]
    [DataRow("!", "!str")]
    [DataRow("!!", "tag:yaml.org,2002:str")]
    [DataRow("!u!", "tag:example.com,2026:str")]
    public void Yaml11_LaterTagAndScalarValueRoundTrip(string handle, string expectedTag)
    {
        var yaml = $"%YAML 1.1\n%TAG {handle} tag:example.com,2026:\n--- first\n...\n--- {handle}str 42\n";
        var stream = YamlStream.Load(new StringReader(yaml));
        AssertSecondScalar(stream);

        foreach (var suppressTags in new[] { true, false })
        {
            using var output = new StringWriter();
            stream.WriteTo(output, suppressTags);
            AssertSecondScalar(YamlStream.Load(new StringReader(output.ToString())));
        }

        void AssertSecondScalar(YamlStream documents)
        {
            Assert.AreEqual(2, documents.Count);
            var scalar = (YamlValue)documents[1].Contents!;
            Assert.AreEqual(expectedTag, scalar.Tag);
            Assert.AreEqual("42", scalar.Scalar.Value);
        }
    }

    [TestMethod]
    public void YamlStream_LoadsUnityStyleDocuments()
    {
        var yaml = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!1 &11\nGameObject:\n  m_Layer: 0\n--- !u!4 &12\nTransform:\n  m_Father: {fileID: 0}\n";

        var stream = YamlStream.Load(new StringReader(yaml));

        Assert.AreEqual(2, stream.Count);
        Assert.AreEqual("tag:unity3d.com,2011:1", stream[0].Contents!.Tag);
        Assert.AreEqual("tag:unity3d.com,2011:4", stream[1].Contents!.Tag);

        using var output = new StringWriter();
        stream.WriteTo(output);
        var reloaded = YamlStream.Load(new StringReader(output.ToString()));
        Assert.AreEqual("tag:unity3d.com,2011:4", reloaded[1].Contents!.Tag);
    }

    private static IParser CreateStreamingParser(string yaml)
        => new Parser<LookAheadBuffer>(new LookAheadBuffer(new StringReader(yaml), Scanner<LookAheadBuffer>.MaxBufferLength));

    private static string ReadTags(IParser parser)
    {
        var tags = new List<string>();
        while (parser.MoveNext())
        {
            if (parser.Current is NodeEvent { Tag: { } tag })
            {
                tags.Add(tag);
            }
        }

        return string.Join("|", tags);
    }
}
