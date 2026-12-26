using System.Collections.Generic;
using System.Linq;
using Elora.SDK.Providers;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Elora.SDK.YooKassa.Tests
{
    public class YooKassaPaymentsProviderTests
    {
        private const string Server = "https://pay.test";
        private const string Player = "player-0123456789abcdef";
        private const string Catalog = "{\"products\":[{\"id\":\"coins_100\",\"title\":\"100 монет\",\"price\":\"99.00\",\"currency\":\"RUB\",\"label\":\"99 ₽\",\"consumable\":true},{\"id\":\"no_ads\",\"title\":\"Без рекламы\",\"price\":\"249.50\",\"currency\":\"RUB\",\"label\":\"249,50 ₽\",\"consumable\":false},{\"id\":\"not_in_game\",\"title\":\"x\",\"price\":\"1.00\",\"currency\":\"RUB\",\"label\":\"1 ₽\",\"consumable\":true}]}";

        private FakePayTransport _transport;
        private YooKassaPaymentsProvider _provider;
        private List<string> _opened;
        private PurchaseWatch _watch;

        [SetUp]
        public void SetUp()
        {
            _transport = new FakePayTransport();
            _opened = new List<string>();
            _watch = null;
            _provider = new YooKassaPaymentsProvider { GameId = "neon-dash", ServerUrl = Server };
            _provider.Use(new PayServerClient(_transport, Server + "/", "neon-dash", Player), _opened.Add, watch => _watch = watch);
            _provider.Configure(new[]
            {
                new ProductDefinition("coins", ProductType.Consumable, new PlatformIdentifier(PlatformId.RuStore, "coins_100")),
                new ProductDefinition("noads", ProductType.NonConsumable, new PlatformIdentifier(PlatformId.RuStore, "no_ads"))
            }, PlatformId.RuStore);
            _transport.Answer("GET", Server + "/v1/catalog?game=neon-dash", 200, Catalog);
            _transport.Answer("GET", Server + "/v1/purchases?game=neon-dash", 200, "{\"purchases\":[]}");
        }

        [Test]
        public void ProviderIsOfferedForRuStoreOnly()
        {
            ProviderPlatformsAttribute attribute = (ProviderPlatformsAttribute)typeof(YooKassaPaymentsProvider).GetCustomAttributes(typeof(ProviderPlatformsAttribute), false).Single();

            CollectionAssert.AreEqual(new[] { PlatformId.RuStore }, attribute.Platforms.ToArray());
        }

        [Test]
        public void SettingsAreRequired()
        {
            YooKassaPaymentsProvider empty = new YooKassaPaymentsProvider { ServerUrl = "pay.test" };

            CollectionAssert.AreEqual(new[] { "Game ID", "Server URL" }, empty.MissingSettings.ToArray());
            Assert.IsEmpty(new YooKassaPaymentsProvider { GameId = " neon-dash " }.MissingSettings);
            Assert.AreEqual(YooKassaPaymentsProvider.DefaultServerUrl, new YooKassaPaymentsProvider().ServerUrl);
        }

        [Test]
        public void MissingSettingsFailTheStart()
        {
            ProviderState? state = null;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("fill in Game ID"));

            new YooKassaPaymentsProvider().Initialize(result => state = result);

            Assert.AreEqual(ProviderState.Failed, state);
        }

        [Test]
        public void CatalogKeepsOnlyProductsOfTheGame()
        {
            ProviderState? state = null;

            _provider.Initialize(result => state = result);

            Assert.AreEqual(ProviderState.Ready, state);
            CollectionAssert.AreEqual(new[] { "coins_100", "no_ads" }, _provider.Products.Select(product => product.Id).ToArray());
            Assert.AreEqual(249.5m, _provider.Products[1].Price.Value);
            Assert.AreEqual("RUB", _provider.Products[1].Price.CurrencyCode);
            Assert.AreEqual("249,50 ₽", _provider.Products[1].Price.Formatted);
            Assert.AreEqual(Player, _transport.LastPlayer);
        }

        [Test]
        public void UnreachableServerFailsTheStart()
        {
            FakePayTransport silent = new FakePayTransport();
            _provider.Use(new PayServerClient(silent, Server, "neon-dash", Player), _opened.Add, watch => _watch = watch);
            ProviderState? state = null;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("did not return the catalog"));

            _provider.Initialize(result => state = result);

            Assert.AreEqual(ProviderState.Failed, state);
        }

        [Test]
        public void PaidPurchasesAreRestoredAtStart()
        {
            FakePayTransport transport = new FakePayTransport();
            transport.Answer("GET", Server + "/v1/catalog?game=neon-dash", 200, Catalog);
            transport.Answer("GET", Server + "/v1/purchases?game=neon-dash", 200, "{\"purchases\":[{\"order\":\"order-7\",\"product\":\"no_ads\",\"consumable\":false}]}");
            _provider.Use(new PayServerClient(transport, Server, "neon-dash", Player), _opened.Add, watch => _watch = watch);

            _provider.Initialize(result => { });

            Assert.AreEqual(1, _provider.Purchases.Count);
            Assert.AreEqual("no_ads", _provider.Purchases[0].ProductId);
            Assert.AreEqual("order-7", _provider.Purchases[0].Token);
        }

        [Test]
        public void PurchaseOpensThePaymentPageAndCompletesWhenPaid()
        {
            _provider.Initialize(result => { });
            _transport.Answer("POST", Server + "/v1/orders", 201, "{\"order\":\"order-1\",\"status\":\"pending\",\"confirmationUrl\":\"https://yoomoney.test/pay/1\"}");
            _transport.Answer("GET", Server + "/v1/orders/order-1", 200, "{\"order\":\"order-1\",\"product\":\"coins_100\",\"status\":\"pending\"}");
            _transport.Answer("GET", Server + "/v1/orders/order-1", 200, "{\"order\":\"order-1\",\"product\":\"coins_100\",\"status\":\"paid\"}");
            PurchaseResult? result = null;
            PlatformPurchase purchase = default;

            _provider.Purchase("coins_100", (outcome, bought) =>
            {
                result = outcome;
                purchase = bought;
            });

            CollectionAssert.AreEqual(new[] { "https://yoomoney.test/pay/1" }, _opened);
            Assert.AreEqual("{\"game\":\"neon-dash\",\"product\":\"coins_100\"}", _transport.Bodies[_transport.Requests.IndexOf("POST " + Server + "/v1/orders")]);
            Assert.IsNull(result);

            _watch.Leave();
            _watch.Return();
            _watch.Tick(0.1f);
            Assert.IsNull(result, "the first answer is pending");
            _watch.Tick(PurchaseWatch.PollSeconds);
            _watch.Tick(PurchaseWatch.PollSeconds);

            Assert.AreEqual(PurchaseResult.Purchased, result);
            Assert.AreEqual("coins_100", purchase.ProductId);
            Assert.AreEqual("order-1", purchase.Token);
            Assert.AreEqual(1, _provider.Purchases.Count);
            Assert.IsTrue(_watch.IsFinished);
        }

        [Test]
        public void CanceledPaymentCancelsThePurchase()
        {
            _provider.Initialize(result => { });
            _transport.Answer("POST", Server + "/v1/orders", 201, "{\"order\":\"order-2\",\"status\":\"pending\",\"confirmationUrl\":\"https://yoomoney.test/pay/2\"}");
            _transport.Answer("GET", Server + "/v1/orders/order-2", 200, "{\"order\":\"order-2\",\"product\":\"coins_100\",\"status\":\"canceled\"}");
            PurchaseResult? result = null;

            _provider.Purchase("coins_100", (outcome, bought) => result = outcome);
            _watch.Leave();
            _watch.Return();
            _watch.Tick(0.1f);

            Assert.AreEqual(PurchaseResult.Cancelled, result);
            Assert.IsEmpty(_provider.Purchases);
        }

        [Test]
        public void UnpaidOrderStopsBlockingSoonAfterThePlayerReturns()
        {
            _provider.Initialize(result => { });
            _transport.Answer("POST", Server + "/v1/orders", 201, "{\"order\":\"order-3\",\"status\":\"pending\",\"confirmationUrl\":\"https://yoomoney.test/pay/3\"}");
            _transport.Answer("GET", Server + "/v1/orders/order-3", 200, "{\"order\":\"order-3\",\"product\":\"coins_100\",\"status\":\"pending\"}");
            PurchaseResult? result = null;
            PurchaseResult? second = null;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("not confirmed yet"));

            _provider.Purchase("coins_100", (outcome, bought) => result = outcome);
            _provider.Purchase("coins_100", (outcome, bought) => second = outcome);
            Assert.AreEqual(PurchaseResult.NotReady, second, "one purchase at a time");

            _watch.Leave();
            _watch.Tick(600f);
            _watch.Return();

            for (float waited = 0f; waited < PurchaseWatch.SecondsAfterReturn + PurchaseWatch.PollSeconds * 2f; waited += 0.5f)
            {
                _watch.Tick(0.5f);
            }

            Assert.AreEqual(PurchaseResult.Cancelled, result);
            Assert.IsEmpty(_provider.Purchases);
        }

        [Test]
        public void ALongFrameAfterReturnDoesNotEndTheWaitBeforeTheServerIsAsked()
        {
            _provider.Initialize(result => { });
            _transport.Answer("POST", Server + "/v1/orders", 201, "{\"order\":\"order-4\",\"status\":\"pending\",\"confirmationUrl\":\"https://yoomoney.test/pay/4\"}");
            _transport.Answer("GET", Server + "/v1/orders/order-4", 200, "{\"order\":\"order-4\",\"product\":\"coins_100\",\"status\":\"paid\"}");
            PurchaseResult? result = null;

            _provider.Purchase("coins_100", (outcome, bought) => result = outcome);
            _watch.Leave();
            _watch.Return();
            _watch.Tick(120f);

            Assert.AreEqual(PurchaseResult.Purchased, result);
        }

        [Test]
        public void WaitEndsWhenThePaymentPageNeverOpened()
        {
            _provider.Initialize(result => { });
            _transport.Answer("POST", Server + "/v1/orders", 201, "{\"order\":\"order-5\",\"status\":\"pending\",\"confirmationUrl\":\"https://yoomoney.test/pay/5\"}");
            _transport.Answer("GET", Server + "/v1/orders/order-5", 200, "{\"order\":\"order-5\",\"product\":\"coins_100\",\"status\":\"pending\"}");
            PurchaseResult? result = null;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("not confirmed yet"));

            _provider.Purchase("coins_100", (outcome, bought) => result = outcome);

            for (float waited = 0f; waited < PurchaseWatch.SecondsBeforeLeaving + PurchaseWatch.PollSeconds * 2f; waited += 0.5f)
            {
                _watch.Tick(0.5f);
            }

            Assert.AreEqual(PurchaseResult.Cancelled, result);
        }

        [Test]
        public void RefusedOrderFailsThePurchaseWithoutOpeningAnything()
        {
            _provider.Initialize(result => { });
            _transport.Answer("POST", Server + "/v1/orders", 409, "{\"error\":\"already_owned\"}");
            PurchaseResult? result = null;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("already_owned"));

            _provider.Purchase("no_ads", (outcome, bought) => result = outcome);

            Assert.AreEqual(PurchaseResult.Failed, result);
            Assert.IsEmpty(_opened);
            Assert.IsNull(_watch);
        }

        [Test]
        public void ConsumeTellsTheServerAndDropsThePurchase()
        {
            FakePayTransport transport = new FakePayTransport();
            transport.Answer("GET", Server + "/v1/catalog?game=neon-dash", 200, Catalog);
            transport.Answer("GET", Server + "/v1/purchases?game=neon-dash", 200, "{\"purchases\":[{\"order\":\"order-9\",\"product\":\"coins_100\",\"consumable\":true}]}");
            transport.Answer("POST", Server + "/v1/orders/order-9/consume", 200, "{\"order\":\"order-9\",\"status\":\"delivered\"}");
            transport.Answer("POST", Server + "/v1/orders/order-8/consume", 409, "{\"error\":\"not_paid\"}");
            _provider.Use(new PayServerClient(transport, Server, "neon-dash", Player), _opened.Add, watch => _watch = watch);
            _provider.Initialize(result => { });
            bool? consumed = null;
            bool? refused = null;

            _provider.Consume(new PlatformPurchase("coins_100", "order-8"), result => refused = result);
            Assert.AreEqual(false, refused);
            Assert.AreEqual(1, _provider.Purchases.Count);

            _provider.Consume(_provider.Purchases[0], result => consumed = result);
            Assert.AreEqual(true, consumed);
            Assert.IsEmpty(_provider.Purchases);
        }

        [Test]
        public void FailedRefreshKeepsKnownPurchases()
        {
            FakePayTransport transport = new FakePayTransport();
            transport.Answer("GET", Server + "/v1/catalog?game=neon-dash", 200, Catalog);
            transport.Answer("GET", Server + "/v1/purchases?game=neon-dash", 200, "{\"purchases\":[{\"order\":\"order-9\",\"product\":\"no_ads\",\"consumable\":false}]}");
            transport.Answer("GET", Server + "/v1/purchases?game=neon-dash", 500, "oops");
            _provider.Use(new PayServerClient(transport, Server, "neon-dash", Player), _opened.Add, watch => _watch = watch);
            _provider.Initialize(result => { });
            bool refreshed = false;

            _provider.RefreshPurchases(() => refreshed = true);

            Assert.IsTrue(refreshed);
            Assert.AreEqual(1, _provider.Purchases.Count);
        }
    }
}
