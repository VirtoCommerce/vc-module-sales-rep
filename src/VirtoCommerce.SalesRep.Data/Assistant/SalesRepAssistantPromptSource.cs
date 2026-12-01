using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using VirtoCommerce.SalesRep.Core.Services.Assistant;

namespace VirtoCommerce.SalesRep.Data.Assistant;

public class SalesRepAssistantPromptSource : ISalesRepAssistantPromptSource
{
    public const string ResourcePrefix = "VirtoCommerce.SalesRep.Assistant.Prompts.";

    private static readonly ConcurrentDictionary<string, string> _prompts = new();

    public virtual Task<string> GetPromptAsync(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return Task.FromResult<string>(null);
        }

        return Task.FromResult(_prompts.GetOrAdd(name, ReadResource));
    }

    protected static string ReadResource(string name)
    {
        using var stream = typeof(SalesRepAssistantPromptSource).Assembly.GetManifestResourceStream($"{ResourcePrefix}{name}.md");
        if (stream == null)
        {
            return null;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = reader.ReadToEnd();

        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
