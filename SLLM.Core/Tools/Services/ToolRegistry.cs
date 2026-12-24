using SLLM.Core.Tools.Models;
using SLLM.Core.Tools.Interfaces;

namespace SLLM.Core.Tools.Services;

public class ToolRegistry
{
    private readonly Dictionary<string, ITool> _tools;
    
    public ToolRegistry(IEnumerable<ITool> tools)
    {
        _tools = tools.ToDictionary( 
            tool => tool.Definition.Name, 
            StringComparer.Ordinal);
    }

    public ITool? GetTool(string name)
    {
        return  _tools.GetValueOrDefault(name);
    }

    public IReadOnlyList<ToolDefinition> GetDefinitions()
    {
        return _tools.Values
            .Select(tool => tool.Definition)
            .OrderBy(tool => tool.Name)
            .ToArray();
    }
}