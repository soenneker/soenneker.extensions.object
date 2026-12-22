using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AwesomeAssertions;

namespace Soenneker.Extensions.Object.Tests;

public class QueryStringTests
{
    [Test]
    public void ToQueryString_preserves_nested_formatting_when_switching_writer_options()
    {
        var indented = new QueryStringJsonContext(new JsonSerializerOptions
        {
            WriteIndented = true,
            IndentCharacter = '\t',
            IndentSize = 1,
            NewLine = "\n",
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        });
        var compact = new QueryStringJsonContext(new JsonSerializerOptions { MaxDepth = 8 });
        var model = new QueryModel { Values = [1, 2] };
        for (int i = 0; i < 3; i++)
        {
            model.ToQueryString(indented.QueryModel).Should().Contain("&Values=%5B%0A%09%091%2C%0A%09%092%0A%09%5D");
            model.ToQueryString(compact.QueryModel).Should().Contain("&Values=%5B1%2C2%5D");
            model.ToQueryString(QueryStringJsonContext.Default.QueryModel).Should().Contain("&values=%5B1%2C2%5D");
        }
    }

    [Test]
    public void ToQueryString_encodes_runs_between_long_plain_segments()
    {
        string plain = new string('a', 256);
        string name = "!" + plain + " /?\u00e9" + plain + "&";
        var model = new QueryModel { Name = name };

        model.ToQueryString(QueryStringJsonContext.Default.QueryModel).Should()
            .Be("?name%26key=" + Uri.EscapeDataString(name) + "&enabled=false&amount=0&explicitNull=");
    }

    [Test]
    public void ToQueryString_honors_metadata_and_escapes_names_and_values()
    {
        var model = new QueryModel { Name = "a & b+", Enabled = true, Amount = 12.5m, Values = [1, 2] };
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            model.ToQueryString(QueryStringJsonContext.Default.QueryModel).Should()
                .Be("?name%26key=a%20%26%20b%2B&enabled=true&amount=12.5&values=%5B1%2C2%5D&explicitNull=");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Test]
    public void ToQueryString_returns_empty_for_null_and_empty_objects()
    {
        QueryModel? model = null;
        model.ToQueryString(QueryStringJsonContext.Default.QueryModel).Should().BeEmpty();
        new EmptyQueryModel().ToQueryString(QueryStringJsonContext.Default.EmptyQueryModel).Should().BeEmpty();
    }

    [Test]
    public void ToQueryString_rejects_non_object_roots()
    {
        Action action = () => 42.ToQueryString(QueryStringJsonContext.Default.Int32);
        action.Should().Throw<ArgumentException>();
    }

    [Test]
    public void ToQueryString_requires_metadata()
    {
        Action action = () => new QueryModel().ToQueryString(null!);
        action.Should().Throw<ArgumentNullException>();
    }

    [Test]
    public void ToQueryString_reuses_buffer_after_large_values_and_invalid_roots()
    {
        var context = QueryStringJsonContext.Default;
        var model = new QueryModel { Name = new string('x', 65536) + "!\u00e9" };
        model.ToQueryString(context.QueryModel).Should().Be("?name%26key=" + new string('x', 65536) + "%21%C3%A9&enabled=false&amount=0&explicitNull=");

        Action invalid = () => 1.ToQueryString(context.Int32);
        invalid.Should().Throw<ArgumentException>().WithParameterName("obj");

        new QueryModel { Name = "a" }.ToQueryString(context.QueryModel).Should().Be("?name%26key=a&enabled=false&amount=0&explicitNull=");
    }
}

public sealed class QueryModel
{
    [JsonPropertyName("name&key")]
    public string? Name { get; init; }
    public bool Enabled { get; init; }
    public decimal Amount { get; init; }
    public int[]? Values { get; init; }
    public string? OmittedNull { get; init; }
    [JsonIgnore]
    public string Ignored => "ignored";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int OmittedDefault { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? ExplicitNull { get; init; }
}

public sealed class EmptyQueryModel;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(QueryModel))]
[JsonSerializable(typeof(EmptyQueryModel))]
[JsonSerializable(typeof(int))]
internal partial class QueryStringJsonContext : JsonSerializerContext;
