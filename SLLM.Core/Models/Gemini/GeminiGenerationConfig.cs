using System;
using System.Collections.Generic;
using System.Text;

namespace SLLM.Core.Models.Gemini;

public class GeminiGenerationConfig
{
    public double? Temperature { get; set; }

    public double? TopP { get; set; }

    public int? MaxOutputTokens { get; set; }
}
