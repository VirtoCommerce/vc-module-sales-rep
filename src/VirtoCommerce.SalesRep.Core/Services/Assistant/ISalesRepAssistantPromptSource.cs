using System.Threading.Tasks;

namespace VirtoCommerce.SalesRep.Core.Services.Assistant;

public interface ISalesRepAssistantPromptSource
{
    /// <summary>The prompt text by name (see <see cref="ModuleConstants.Assistant.Prompts"/>); null when there is none.</summary>
    Task<string> GetPromptAsync(string name);
}
