---
title: Documents and streams
---

YAML supports multiple documents in a single stream.

When you need:

- a lossless representation with trivia and spans, use the syntax APIs (for example [`YamlSyntaxTree`](xref:SharpYaml.Syntax.YamlSyntaxTree))
- a structured node representation for dynamic manipulation, use the model APIs (for example [`YamlStream`](xref:SharpYaml.Model.YamlStream))

## Load a multi-document stream

```csharp
using System.IO;
using SharpYaml.Model;

var yaml = """
---
a: 1
---
b: 2
""";

var stream = YamlStream.Load(new StringReader(yaml));

var first = stream[0];
var second = stream[1];
```

## Serialize back to text

Calling `ToString()` on a [`YamlDocument`](xref:SharpYaml.Model.YamlDocument) or [`YamlStream`](xref:SharpYaml.Model.YamlStream)
preserves the model's tag directives for later writes. In the formatted text, tags without a matching handle
use verbatim form, such as `!<tag:example.com,2026:test>`.

```csharp
var text = stream.ToString();
```

`WriteTo(writer)` also writes the `%YAML` and `%TAG` directives of each document, and ends a document with `...` when
directives follow. Pass `suppressDocumentTags: true` to leave out the `%TAG` lines, as `ToString()` does.
