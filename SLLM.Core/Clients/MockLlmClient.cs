using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using System.Runtime.CompilerServices;

public class MockLlmClient : ILlmClient
{
    private const string answer = "Lorem Ipsum — це просто текст-заповнювач для поліграфічної та верстки. Lorem Ipsum є стандартним текстом-заповнювачем у цій галузі з 1966 року, коли дизайнери Letraset та Джеймс Мослі, бібліотекар друкарської бібліотеки St Bride у Лондоні, взяли переклад Цицерона 1914 року та переробили його, щоб створити текст-заповнювач для аркушів Body Type у Letraset. Він пережив не лише багато десятиліть, але й перейшов у електронну верстку, залишаючись по суті незмінним. Він став популярним завдяки цим аркушам, а нещодавно — завдяки програмному забезпеченню для настільних версток, такому як Aldus PageMaker та Microsoft Word, включаючи версії Lorem Ipsum.";
    public async IAsyncEnumerable<string> GetAnswerAsync(IReadOnlyList<ChatMessage> messages,
        [EnumeratorCancellation]
        CancellationToken cancellationToken = default)
    {
        if (messages.Count == 0)
        {
            yield break;
        }

        foreach (var word in answer.Split(" "))
        {
            await Task.Delay(200, cancellationToken);

            yield return $"{word} ";
        }
    }
}