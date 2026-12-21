#!/usr/bin/env -S dotnet --
#:sdk Microsoft.NET.Sdk
#:property TargetFramework=net10.0
#:property PublishAot=false
#:property IsAotCompatible=false
#:property ManagePackageVersionsCentrally=false
#:package JsonSchema.Net@9.7.1
#:package YamlDotNet@18.1.1

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Json.Schema;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

// Standalone development tool that adds no dependencies to Discovery.
// dotnet run scripts/validate-openapi.cs

try
{
    var root = Path.Combine(ScriptDirectory(), "openapi-3.2-validation", "schemas");
    var specPath = Path.GetFullPath(Path.Combine(ScriptDirectory(), "..", "docs", "openapi", "openapi.yaml"));
    using var document = ReadDocument(specPath);

    var (structure, schemaBase, dialect) = LoadSchemas(root);
    var options = new EvaluationOptions { OutputFormat = OutputFormat.List, RequireFormatValidation = true };

    VerifyValidator(structure, schemaBase, dialect);

    var failed = !Validate("schema/2026-11-12", structure, document.RootElement, options);

    failed |= !Validate("schema-base/2026-11-12", schemaBase, document.RootElement, options);
    failed |= !ValidateComponents(document.RootElement, dialect, options);
    Console.WriteLine(failed ? "Validation failed." : "Validation passed.");

    return failed ? 1 : 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"Validation could not complete: {error.Message}");

    return 2;
}

static string ScriptDirectory([CallerFilePath] string file = "")
    => Path.GetDirectoryName(Path.GetFullPath(file))!;

static (JsonSchema Structure, JsonSchema SchemaBase, JsonSchema Dialect) LoadSchemas(string root)
{
    // Register the exact bundled resources under their original $id URIs.
    // No HTTP retrieval delegate is installed, including on the global fallback.
    var registry = new SchemaRegistry { Fetch = (_, _) => null };

    SchemaRegistry.Global.Fetch = (_, _) => null;

    var options = new BuildOptions { SchemaRegistry = registry, Dialect = Dialect.Draft202012 };
    var standard = Path.Combine(root, "json-schema", "draft-2020-12");
    var openapi = Path.Combine(root, "openapi");

    foreach (var name in new[] { "core", "applicator", "unevaluated", "validation", "meta-data",
                 "format-annotation", "format-assertion", "content" })
    {
        JsonSchema.FromFile(Path.Combine(standard, "meta", $"{name}.json"), options);
    }

    JsonSchema.FromFile(Path.Combine(standard, "schema.json"), options);
    JsonSchema.FromFile(Path.Combine(openapi, "meta-2026-02-26.json"), options);

    var dialect = JsonSchema.FromFile(Path.Combine(openapi, "dialect-2026-02-26.json"), options);
    var structure = JsonSchema.FromFile(Path.Combine(openapi, "schema-2026-11-12.json"), options);
    var schemaBase = JsonSchema.FromFile(Path.Combine(openapi, "schema-base-2026-11-12.json"), options);

    return (structure, schemaBase, dialect);
}

static void VerifyValidator(JsonSchema structure, JsonSchema schemaBase, JsonSchema dialect)
{
    // Fail closed if reference/dynamic-anchor resolution is not working. The structural
    // schema deliberately permits invalid Schema Object keywords, but schema-base must not.
    var options = new EvaluationOptions { OutputFormat = OutputFormat.Flag };
    using var valid = JsonDocument.Parse("""
        {"openapi":"3.2.1","info":{"title":"Control","version":"1"},
         "components":{"schemas":{"Test":{"type":"object","properties":{"Name":{"type":"string"}}}}}}
        """);
    using var invalidStructure = JsonDocument.Parse("""
        {"openapi":"3.2.1","info":{"title":"Control"},"paths":{}}
        """);
    using var invalidComponent = JsonDocument.Parse("""
        {"openapi":"3.2.1","info":{"title":"Control","version":"1"},
         "components":{"schemas":{"Test":{"type":"object","properties":{"Name":{"type":"invalid-type"}}}}}}
        """);
    using var invalidInline = JsonDocument.Parse("""
        {"openapi":"3.2.1","info":{"title":"Control","version":"1"},
         "paths":{"/test":{"get":{"parameters":[{"name":"x","in":"query","schema":{"type":"invalid-type"}}],
         "responses":{"200":{"description":"OK"}}}}}}
        """);
    using var invalidVocabulary = JsonDocument.Parse("""
        {"type":"string","xml":{"nodeType":"invalid-node"}}
        """);

    Expect(structure, valid.RootElement, true, options, "valid document");
    Expect(schemaBase, valid.RootElement, true, options, "valid Schema Object");
    Expect(structure, invalidStructure.RootElement, false, options, "missing required info.version");
    Expect(structure, invalidComponent.RootElement, true, options, "structure-only Schema Object check");
    Expect(schemaBase, invalidComponent.RootElement, false, options, "invalid nested component Schema Object");
    Expect(schemaBase, invalidInline.RootElement, false, options, "invalid inline Schema Object");
    Expect(dialect, invalidVocabulary.RootElement, false, options, "invalid OpenAPI-specific vocabulary");
    Console.WriteLine("Validator self-checks: passed (7 controls).");
}

static void Expect(JsonSchema schema, JsonElement instance, bool expected, EvaluationOptions options, string label)
{
    if (schema.Evaluate(instance, options).IsValid != expected)
    {
        throw new InvalidOperationException($"Validator self-check failed: {label}.");
    }
}

static bool Validate(string label, JsonSchema schema, JsonElement instance, EvaluationOptions options)
{
    var result = schema.Evaluate(instance, options);

    if (result.IsValid)
    {
        Console.WriteLine($"{label}: passed (0 errors)");

        return true;
    }

    Console.WriteLine($"{label}: FAILED");
    PrintErrors(result, label);

    return false;
}

static bool ValidateComponents(JsonElement document, JsonSchema dialect, EvaluationOptions options)
{
    if (document.ValueKind != JsonValueKind.Object)
    {
        return false;
    }

    if (!document.TryGetProperty("components", out var components))
    {
        Console.WriteLine("Component Schema Objects (0): passed (0 errors)");

        return true;
    }

    if (components.ValueKind != JsonValueKind.Object)
    {
        return false;
    }

    if (!components.TryGetProperty("schemas", out var schemas))
    {
        Console.WriteLine("Component Schema Objects (0): passed (0 errors)");

        return true;
    }

    if (schemas.ValueKind != JsonValueKind.Object)
    {
        return false;
    }

    var count = 0;
    var failures = 0;

    foreach (var component in schemas.EnumerateObject())
    {
        count++;

        var result = dialect.Evaluate(component.Value, options);

        if (result.IsValid)
        {
            continue;
        }

        failures++;
        PrintErrors(result, $"components.schemas.{component.Name}");
    }

    Console.WriteLine($"Component Schema Objects ({count}): {failures} invalid schema(s)");

    return failures == 0;
}

static void PrintErrors(EvaluationResults result, string label)
{
    if (!result.IsValid && result.Errors is { Count: > 0 } errors)
    {
        foreach (var (keyword, message) in errors)
        {
            Console.Error.WriteLine($"  {label} #{result.InstanceLocation} [{keyword}]: {message}");
        }
    }

    if (result.Details is { Count: > 0 } details)
    {
        foreach (var detail in details.Where(item => !item.IsValid))
        {
            PrintErrors(detail, label);
        }
    }
}

static JsonDocument ReadDocument(string path)
{
    if (Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
    {
        return JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions
        {
            AllowDuplicateProperties = false,
            MaxDepth = 128
        });
    }

    // Use YAML representation nodes rather than untyped CLR deserialization. This
    // preserves quoted strings and numeric tokens (including UInt64.MaxValue).
    using var reader = File.OpenText(path);
    var yaml = new YamlStream();

    yaml.Load(reader);

    if (yaml.Documents.Count != 1)
    {
        throw new InvalidDataException("Exactly one YAML document is required.");
    }

    using var buffer = new MemoryStream();

    using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { MaxDepth = 128 }))
    {
        var remaining = 1_000_000;

        WriteYaml(writer, yaml.Documents[0].RootNode, 0, ref remaining);
    }

    return JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 128 });
}

static void WriteYaml(Utf8JsonWriter writer, YamlNode node, int depth, ref int remaining)
{
    // Bound alias expansion and reject cyclic YAML graphs.
    if (depth > 120 || --remaining < 0)
    {
        throw new InvalidDataException("YAML nesting or node limit exceeded.");
    }

    switch (node)
    {
        case YamlMappingNode map:
            if (!map.Tag.IsEmpty && map.Tag != "tag:yaml.org,2002:map")
            {
                throw new InvalidDataException("Unsupported YAML mapping tag.");
            }

            WriteMapping(writer, map, depth, ref remaining);
            break;
        case YamlSequenceNode sequence:
            if (!sequence.Tag.IsEmpty && sequence.Tag != "tag:yaml.org,2002:seq")
            {
                throw new InvalidDataException("Unsupported YAML sequence tag.");
            }

            writer.WriteStartArray();

            foreach (var child in sequence.Children)
            {
                WriteYaml(writer, child, depth + 1, ref remaining);
            }

            writer.WriteEndArray();
            break;
        case YamlScalarNode scalar:
            WriteScalar(writer, scalar);
            break;
        default:
            throw new InvalidDataException("Unsupported YAML node.");
    }
}

static void WriteMapping(Utf8JsonWriter writer, YamlMappingNode map, int depth, ref int remaining)
{
    writer.WriteStartObject();

    var seen = new HashSet<string>(StringComparer.Ordinal);

    foreach (var (key, value) in map.Children)
    {
        if (key is not YamlScalarNode scalar || scalar.Value is null || ScalarKind(scalar) != JsonValueKind.String)
        {
            throw new InvalidDataException("YAML object keys must be strings. Quote HTTP status codes.");
        }

        if (!seen.Add(scalar.Value))
        {
            throw new InvalidDataException($"Duplicate YAML key: {scalar.Value}");
        }

        if (scalar.Value == "<<" && scalar.Style == ScalarStyle.Plain)
        {
            throw new InvalidDataException("YAML merge keys are not supported. Use explicit properties.");
        }

        writer.WritePropertyName(scalar.Value);
        WriteYaml(writer, value, depth + 1, ref remaining);
    }

    writer.WriteEndObject();
}

static JsonValueKind ScalarKind(YamlScalarNode scalar)
{
    if (scalar.Tag == "tag:yaml.org,2002:str")
    {
        return JsonValueKind.String;
    }

    if (scalar.Tag == "tag:yaml.org,2002:null")
    {
        return JsonValueKind.Null;
    }

    if (!scalar.Tag.IsEmpty)
    {
        throw new InvalidDataException($"Unsupported explicit YAML scalar tag: {scalar.Tag}");
    }

    if (scalar.Style != ScalarStyle.Plain)
    {
        return JsonValueKind.String;
    }

    var value = scalar.Value;

    if (value is null or "" or "~" or "null" or "Null" or "NULL")
    {
        return JsonValueKind.Null;
    }

    if (value is "true" or "True" or "TRUE")
    {
        return JsonValueKind.True;
    }

    if (value is "false" or "False" or "FALSE")
    {
        return JsonValueKind.False;
    }

    if (YamlScalarPatterns.Number().IsMatch(value))
    {
        return JsonValueKind.Number;
    }

    if (YamlScalarPatterns.NonFiniteNumber().IsMatch(value))
    {
        throw new InvalidDataException("Non-finite YAML numbers are not representable in JSON.");
    }

    return JsonValueKind.String;
}

static void WriteScalar(Utf8JsonWriter writer, YamlScalarNode scalar)
{
    switch (ScalarKind(scalar))
    {
        case JsonValueKind.Null: writer.WriteNullValue();
        break;
        case JsonValueKind.True: writer.WriteBooleanValue(true);
        break;
        case JsonValueKind.False: writer.WriteBooleanValue(false);
        break;
        case JsonValueKind.Number: writer.WriteRawValue(NormalizeNumber(scalar.Value!));
        break;
        default: writer.WriteStringValue(scalar.Value ?? string.Empty);
        break;
    }
}

static string NormalizeNumber(string value)
{
    if (value.StartsWith("0x", StringComparison.Ordinal))
    {
        return BigInteger.Parse(
            "0" + value[2..],
            NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
    }

    if (value.StartsWith("0o", StringComparison.Ordinal))
    {
        var number = BigInteger.Zero;

        foreach (var digit in value.AsSpan(2))
        {
            number = number * 8 + (digit - '0');
        }

        return number.ToString(CultureInfo.InvariantCulture);
    }

    // Convert YAML decimal spellings to JSON without rounding to double.
    var sign = value.StartsWith('-') ? "-" : "";

    value = value.TrimStart('+', '-');

    var exponentIndex = value.IndexOfAny(['e', 'E']);
    var exponent = exponentIndex < 0 ? "" : value[exponentIndex..];
    var mantissa = exponentIndex < 0 ? value : value[..exponentIndex];
    var parts = mantissa.Split('.', 2);
    var whole = parts[0].TrimStart('0');

    if (whole.Length == 0)
    {
        whole = "0";
    }

    var fraction = parts switch
    {
        [_, ""] => ".0",
        [_, var digits] => "." + digits,
        _ => ""
    };

    return sign + whole + fraction + exponent;
}

internal static partial class YamlScalarPatterns
{
    [GeneratedRegex(@"^(?:0x[0-9a-fA-F]+|0o[0-7]+|[-+]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][-+]?[0-9]+)?)$",
        RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    internal static partial Regex Number();

    [GeneratedRegex(@"^(?:[-+]?\.(?:inf|Inf|INF)|\.(?:nan|NaN|NAN))$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    internal static partial Regex NonFiniteNumber();
}
