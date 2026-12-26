using System;

namespace Elora.SDK.YooKassa
{
    public interface IPayTransport
    {
        void Send(string method, string url, string playerId, string body, Action<int, string> onResponse);
    }
}
