using System;
using System.Collections.Generic;
using System.Globalization;
using Elora.SDK.Providers;
using Elora.SDK.Services.Json;

namespace Elora.SDK.YooKassa
{
    public class PayServerClient
    {
        private const int Success = 200;
        private const int Created = 201;

        private readonly IPayTransport _transport;
        private readonly string _serverUrl;
        private readonly string _gameId;
        private readonly string _playerId;
        private readonly JsonParser _parser = new JsonParser();
        private readonly JsonWriter _writer = new JsonWriter();

        public PayServerClient(IPayTransport transport, string serverUrl, string gameId, string playerId)
        {
            _transport = transport;
            _serverUrl = serverUrl.TrimEnd('/');
            _gameId = gameId;
            _playerId = playerId;
        }

        public void Catalog(Action<List<PlatformProduct>> onLoaded)
        {
            Get("/v1/catalog?game=" + Uri.EscapeDataString(_gameId), response =>
            {
                if (response == null || response.TryGetValue("products", out object value) == false || value is List<object> items == false)
                {
                    onLoaded(null);
                    return;
                }

                List<PlatformProduct> products = new List<PlatformProduct>();

                foreach (object item in items)
                {
                    if (item is Dictionary<string, object> product && decimal.TryParse(Text(product, "price"), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal price))
                    {
                        products.Add(new PlatformProduct(Text(product, "id"), new ProductPrice(price, Text(product, "currency"), Text(product, "label"))));
                    }
                }

                onLoaded(products);
            });
        }

        public void Purchases(Action<List<PlatformPurchase>> onLoaded)
        {
            Get("/v1/purchases?game=" + Uri.EscapeDataString(_gameId), response =>
            {
                if (response == null || response.TryGetValue("purchases", out object value) == false || value is List<object> items == false)
                {
                    onLoaded(null);
                    return;
                }

                List<PlatformPurchase> purchases = new List<PlatformPurchase>();

                foreach (object item in items)
                {
                    if (item is Dictionary<string, object> purchase)
                    {
                        purchases.Add(new PlatformPurchase(Text(purchase, "product"), Text(purchase, "order")));
                    }
                }

                onLoaded(purchases);
            });
        }

        public void CreateOrder(string productId, Action<PayOrder> onCreated)
        {
            string body = _writer.Write(new Dictionary<string, object> { { "game", _gameId }, { "product", productId } });

            _transport.Send("POST", _serverUrl + "/v1/orders", _playerId, body, (status, text) =>
            {
                Dictionary<string, object> response = Parse(text);
                string order = Text(response, "order");
                string page = Text(response, "confirmationUrl");
                bool created = status == Created && order.Length > 0 && page.Length > 0;
                onCreated(created ? new PayOrder(order, page, "") : new PayOrder("", "", ErrorOf(status, response)));
            });
        }

        public void OrderStatus(string orderId, Action<PayOrderStatus> onStatus)
        {
            Get("/v1/orders/" + Uri.EscapeDataString(orderId), response => onStatus(StatusOf(Text(response, "status"))));
        }

        public void Consume(string orderId, Action<bool> onConsumed)
        {
            _transport.Send("POST", _serverUrl + "/v1/orders/" + Uri.EscapeDataString(orderId) + "/consume", _playerId, "{}", (status, text) =>
            {
                onConsumed(status == Success && Text(Parse(text), "status") == "delivered");
            });
        }

        private void Get(string path, Action<Dictionary<string, object>> onResponse)
        {
            _transport.Send("GET", _serverUrl + path, _playerId, "", (status, text) => onResponse(status == Success ? Parse(text) : null));
        }

        private PayOrderStatus StatusOf(string status)
        {
            switch (status)
            {
                case "paid":
                case "delivered":
                    return PayOrderStatus.Paid;

                case "canceled":
                    return PayOrderStatus.Canceled;

                case "pending":
                    return PayOrderStatus.Pending;

                default:
                    return PayOrderStatus.Unknown;
            }
        }

        private string ErrorOf(int status, Dictionary<string, object> response)
        {
            string error = Text(response, "error");
            return error.Length > 0 ? error : "http_" + status.ToString(CultureInfo.InvariantCulture);
        }

        private Dictionary<string, object> Parse(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            try
            {
                return _parser.Parse(text) as Dictionary<string, object>;
            }
            catch (FormatException)
            {
                return null;
            }
        }

        private string Text(Dictionary<string, object> values, string key)
        {
            return values != null && values.TryGetValue(key, out object value) && value is string text ? text : "";
        }
    }
}
