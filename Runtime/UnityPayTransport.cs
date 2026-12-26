using System;
using System.Text;
using UnityEngine.Networking;

namespace Elora.SDK.YooKassa
{
    public class UnityPayTransport : IPayTransport
    {
        private const int TimeoutSeconds = 20;
        private const string PlayerHeader = "X-Elora-Player";

        public void Send(string method, string url, string playerId, string body, Action<int, string> onResponse)
        {
            UnityWebRequest request = new UnityWebRequest(url, method);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = TimeoutSeconds;
            request.SetRequestHeader(PlayerHeader, playerId);

            if (string.IsNullOrEmpty(body) == false)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.SetRequestHeader("Content-Type", "application/json");
            }

            request.SendWebRequest().completed += operation =>
            {
                int status = (int)request.responseCode;
                string text = request.downloadHandler.text;
                request.Dispose();
                onResponse(status, text);
            };
        }
    }
}
