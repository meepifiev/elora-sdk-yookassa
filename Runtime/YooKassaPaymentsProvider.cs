using System;
using System.Collections.Generic;
using Elora.SDK.Providers;
using UnityEngine;

namespace Elora.SDK.YooKassa
{
    [Serializable]
    [ProviderPlatforms(PlatformId.RuStore)]
    public class YooKassaPaymentsProvider : IPaymentsProvider, IRequiredSettings
    {
        public const string DefaultServerUrl = "https://pay.elora-entertainment.ru";

        [SerializeField] private string _gameId = "";
        [SerializeField] private string _serverUrl = DefaultServerUrl;

        private readonly List<PlatformProduct> _products = new List<PlatformProduct>();
        private readonly List<PlatformPurchase> _purchases = new List<PlatformPurchase>();
        private readonly HashSet<string> _configured = new HashSet<string>();
        private PayServerClient _client;
        private PurchaseWatch _watch;
        private bool _isCreatingOrder;
        private Action<string> _openPage = Application.OpenURL;
        private Action<PurchaseWatch> _run = PayRunner.Run;

        public IReadOnlyList<PlatformProduct> Products => _products;
        public IReadOnlyList<PlatformPurchase> Purchases => _purchases;

        public string GameId
        {
            get => (_gameId ?? "").Trim();
            set => _gameId = value;
        }

        public string ServerUrl
        {
            get => (_serverUrl ?? "").Trim().TrimEnd('/');
            set => _serverUrl = value;
        }

        public IReadOnlyList<string> MissingSettings
        {
            get
            {
                List<string> missing = new List<string>();

                if (GameId.Length == 0)
                {
                    missing.Add("Game ID");
                }

                if (ServerUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) == false && ServerUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) == false)
                {
                    missing.Add("Server URL");
                }

                return missing;
            }
        }

        public void Use(PayServerClient client, Action<string> openPage, Action<PurchaseWatch> run)
        {
            _client = client;
            _openPage = openPage;
            _run = run;
        }

        public void Configure(IReadOnlyList<ProductDefinition> products, PlatformId platform)
        {
            _configured.Clear();

            foreach (ProductDefinition definition in products)
            {
                _configured.Add(definition.PlatformIdFor(platform));
            }
        }

        public void Initialize(Action<ProviderState> onInitialized)
        {
            if (_client == null)
            {
                if (MissingSettings.Count > 0)
                {
                    Debug.LogWarning("[Elora SDK] YooKassa: fill in " + string.Join(", ", MissingSettings) + " in the Elora SDK window, Modules, Purchases.");
                    onInitialized(ProviderState.Failed);
                    return;
                }

                _client = new PayServerClient(new UnityPayTransport(), ServerUrl, GameId, new PlayerIdentity().Id);
            }

            _client.Catalog(products =>
            {
                if (products == null)
                {
                    Debug.LogWarning("[Elora SDK] YooKassa: the payments server did not return the catalog of game " + GameId + ".");
                    onInitialized(ProviderState.Failed);
                    return;
                }

                _products.Clear();

                foreach (PlatformProduct product in products)
                {
                    if (_configured.Contains(product.Id))
                    {
                        _products.Add(product);
                    }
                }

                RefreshPurchases(() => onInitialized(ProviderState.Ready));
            });
        }

        public void Purchase(string platformProductId, Action<PurchaseResult, PlatformPurchase> onResult)
        {
            if (_client == null || _isCreatingOrder || (_watch != null && _watch.IsFinished == false))
            {
                onResult(PurchaseResult.NotReady, default);
                return;
            }

            _isCreatingOrder = true;
            _client.CreateOrder(platformProductId, order =>
            {
                _isCreatingOrder = false;

                if (order.IsCreated == false)
                {
                    Debug.LogWarning("[Elora SDK] YooKassa: the order was not created: " + order.Error + ".");
                    onResult(PurchaseResult.Failed, default);
                    return;
                }

                _watch = new PurchaseWatch(_client, order.Id, status => OnFinished(status, new PlatformPurchase(platformProductId, order.Id), onResult));
                _run(_watch);
                _openPage(order.PaymentPage);
            });
        }

        public void Consume(PlatformPurchase purchase, Action<bool> onConsumed)
        {
            if (_client == null)
            {
                onConsumed(false);
                return;
            }

            _client.Consume(purchase.Token, consumed =>
            {
                if (consumed)
                {
                    _purchases.RemoveAll(owned => owned.Token == purchase.Token);
                }

                onConsumed(consumed);
            });
        }

        public void RefreshPurchases(Action onRefreshed)
        {
            if (_client == null)
            {
                onRefreshed();
                return;
            }

            _client.Purchases(purchases =>
            {
                if (purchases != null)
                {
                    _purchases.Clear();
                    _purchases.AddRange(purchases);
                }

                onRefreshed();
            });
        }

        private void OnFinished(PayOrderStatus status, PlatformPurchase purchase, Action<PurchaseResult, PlatformPurchase> onResult)
        {
            if (status == PayOrderStatus.Pending)
            {
                Debug.LogWarning("[Elora SDK] YooKassa: the payment is not confirmed yet. If it goes through, the purchase comes with EloraSDK.Payments.RestorePurchases.");
            }

            if (status != PayOrderStatus.Paid)
            {
                onResult(PurchaseResult.Cancelled, default);
                return;
            }

            _purchases.Add(purchase);
            onResult(PurchaseResult.Purchased, purchase);
        }
    }
}
