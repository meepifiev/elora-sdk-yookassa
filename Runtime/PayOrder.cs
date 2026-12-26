namespace Elora.SDK.YooKassa
{
    public readonly struct PayOrder
    {
        public PayOrder(string id, string paymentPage, string error)
        {
            Id = id;
            PaymentPage = paymentPage;
            Error = error;
        }

        public string Id { get; }
        public string PaymentPage { get; }
        public string Error { get; }
        public bool IsCreated => string.IsNullOrEmpty(Error);
    }
}
