using System;

namespace Elora.SDK.YooKassa
{
    public class PurchaseWatch
    {
        public const float PollSeconds = 2f;
        public const float SecondsBeforeLeaving = 30f;
        public const float SecondsAfterReturn = 20f;
        public const float MaximumSeconds = 900f;

        private const float LongestStep = 1f;

        private readonly PayServerClient _client;
        private readonly string _orderId;
        private readonly Action<PayOrderStatus> _onFinished;
        private float _sincePoll;
        private float _total;
        private float _sinceReturn;
        private bool _left;
        private bool _returned;
        private bool _asking;

        public PurchaseWatch(PayServerClient client, string orderId, Action<PayOrderStatus> onFinished)
        {
            _client = client;
            _orderId = orderId;
            _onFinished = onFinished;
        }

        public bool IsFinished { get; private set; }

        public void Leave()
        {
            _left = true;
            _returned = false;
        }

        public void Return()
        {
            if (_left == false || _returned || IsFinished)
            {
                return;
            }

            _returned = true;
            _sinceReturn = 0f;
            _sincePoll = PollSeconds;
        }

        public void Tick(float seconds)
        {
            if (IsFinished)
            {
                return;
            }

            float step = Math.Min(Math.Max(seconds, 0f), LongestStep);
            _total += step;
            _sincePoll += step;

            if (_returned)
            {
                _sinceReturn += step;
            }

            if (_asking || _sincePoll < PollSeconds)
            {
                return;
            }

            _sincePoll = 0f;
            _asking = true;
            _client.OrderStatus(_orderId, OnStatus);
        }

        private void OnStatus(PayOrderStatus status)
        {
            _asking = false;

            if (IsFinished)
            {
                return;
            }

            if (status == PayOrderStatus.Paid || status == PayOrderStatus.Canceled)
            {
                Finish(status);
            }
            else if (IsExpired)
            {
                Finish(PayOrderStatus.Pending);
            }
        }

        private bool IsExpired
        {
            get
            {
                if (_returned)
                {
                    return _sinceReturn >= SecondsAfterReturn;
                }

                return _total >= (_left ? MaximumSeconds : SecondsBeforeLeaving);
            }
        }

        private void Finish(PayOrderStatus status)
        {
            IsFinished = true;
            _onFinished(status);
        }
    }
}
