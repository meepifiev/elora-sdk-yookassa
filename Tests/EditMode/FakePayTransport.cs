using System;
using System.Collections.Generic;

namespace Elora.SDK.YooKassa.Tests
{
    public class FakePayTransport : IPayTransport
    {
        private readonly Dictionary<string, Queue<KeyValuePair<int, string>>> _answers = new Dictionary<string, Queue<KeyValuePair<int, string>>>();

        public List<string> Requests { get; } = new List<string>();
        public List<string> Bodies { get; } = new List<string>();
        public string LastPlayer { get; private set; }

        public void Answer(string method, string url, int status, string body)
        {
            string key = method + " " + url;

            if (_answers.TryGetValue(key, out Queue<KeyValuePair<int, string>> queue) == false)
            {
                queue = new Queue<KeyValuePair<int, string>>();
                _answers[key] = queue;
            }

            queue.Enqueue(new KeyValuePair<int, string>(status, body));
        }

        public void Send(string method, string url, string playerId, string body, Action<int, string> onResponse)
        {
            string key = method + " " + url;
            Requests.Add(key);
            Bodies.Add(body);
            LastPlayer = playerId;

            if (_answers.TryGetValue(key, out Queue<KeyValuePair<int, string>> queue) == false || queue.Count == 0)
            {
                onResponse(0, "");
                return;
            }

            KeyValuePair<int, string> answer = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
            onResponse(answer.Key, answer.Value);
        }
    }
}
