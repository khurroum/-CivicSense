using System.Globalization;
using System.Text.Json;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;

namespace CivicSense.Facade.Implementation
{
    // Talks to the SSLCommerz v4 API.
    public class SslCommerzClient : ISslCommerzClient
    {
        private readonly HttpClient _http;
        private readonly SslCommerzSettings _settings;

        public SslCommerzClient(
            HttpClient http, SslCommerzSettings settings)
        {
            _http = http;
            _settings = settings;
        }

        public async Task<string> StartAsync(SslCommerzOrder order)
        {
            // A sandbox store can be shared with other developers,
            // so residents' contact details are sent only when live.
            bool test = _settings.Sandbox;

            var form = new Dictionary<string, string>
            {
                ["store_id"] = _settings.StoreId,
                ["store_passwd"] = _settings.StorePassword,
                ["total_amount"] = order.Amount.ToString(
                    "0.00", CultureInfo.InvariantCulture),
                ["currency"] = "BDT",
                ["tran_id"] = order.TransactionId,
                ["success_url"] = order.ReturnUrl,
                ["fail_url"] = order.ReturnUrl,
                ["cancel_url"] = order.ReturnUrl,
                ["emi_option"] = "0",
                ["cus_name"] = test
                    ? "CivicSense resident" : order.CustomerName,
                ["cus_email"] = test
                    ? "resident@example.com" : order.CustomerEmail,
                ["cus_phone"] =
                    test || string.IsNullOrWhiteSpace(order.CustomerPhone)
                        ? "01700000000" : order.CustomerPhone,
                ["cus_add1"] = "Bangladesh",
                ["cus_city"] = "Dhaka",
                ["cus_country"] = "Bangladesh",
                ["shipping_method"] = "NO",
                ["num_of_item"] = "1",
                ["product_name"] = order.ProductName,
                ["product_category"] = "Service",
                ["product_profile"] = "non-physical-goods"
            };

            if (!string.IsNullOrWhiteSpace(order.NotifyUrl))
                form["ipn_url"] = order.NotifyUrl;

            using var json = await SendAsync(
                new HttpRequestMessage(
                    HttpMethod.Post, "/gwprocess/v4/api.php")
                {
                    Content = new FormUrlEncodedContent(form)
                });

            string page = Text(json.RootElement, "GatewayPageURL");

            if (Text(json.RootElement, "status") != "SUCCESS" ||
                !IsGatewayPage(page))
            {
                throw new SslCommerzException(
                    "SSLCommerz did not start the payment: " +
                    Text(json.RootElement, "failedreason"));
            }

            return page;
        }

        public async Task<SslCommerzPayment?> FindAsync(
            string transactionId, string? validationId)
        {
            if (!string.IsNullOrWhiteSpace(validationId))
            {
                var direct = await ValidateAsync(validationId);

                if (direct.IsPaid &&
                    direct.TransactionId == transactionId)
                    return direct;
            }

            using var json = await SendAsync(Query(
                "/validator/api/merchantTransIDvalidationAPI.php",
                "tran_id", transactionId));

            if (Text(json.RootElement, "APIConnect") != "DONE")
                throw new SslCommerzException(
                    "SSLCommerz refused the status request.");

            if (!json.RootElement.TryGetProperty(
                    "element", out var list) ||
                list.ValueKind != JsonValueKind.Array)
                return null;

            var found = list.EnumerateArray()
                .Select(Read)
                .Where(x => x.TransactionId == transactionId)
                .ToList();

            var paid = found.FirstOrDefault(x => x.IsPaid);

            // A successful payment is confirmed through the
            // validation API, as SSLCommerz asks merchants to do.
            return paid == null
                ? found.FirstOrDefault()
                : await ValidateAsync(paid.ValidationId);
        }

        private async Task<SslCommerzPayment> ValidateAsync(
            string validationId)
        {
            using var json = await SendAsync(Query(
                "/validator/api/validationserverAPI.php",
                "val_id", validationId));

            if (Text(json.RootElement, "APIConnect") != "DONE")
                throw new SslCommerzException(
                    "SSLCommerz refused the validation request.");

            return Read(json.RootElement);
        }

        private HttpRequestMessage Query(
            string path, string name, string value)
        {
            return new HttpRequestMessage(
                HttpMethod.Get,
                $"{path}?{name}={Uri.EscapeDataString(value)}" +
                $"&store_id={Uri.EscapeDataString(_settings.StoreId)}" +
                "&store_passwd=" +
                Uri.EscapeDataString(_settings.StorePassword) +
                "&v=1&format=json");
        }

        private async Task<JsonDocument> SendAsync(
            HttpRequestMessage message)
        {
            try
            {
                using (message)
                using (var response = await _http.SendAsync(message))
                {
                    response.EnsureSuccessStatusCode();

                    var json = JsonDocument.Parse(
                        await response.Content.ReadAsStringAsync());

                    if (json.RootElement.ValueKind ==
                        JsonValueKind.Object)
                        return json;

                    json.Dispose();
                    throw new SslCommerzException(
                        "SSLCommerz sent an unexpected answer.");
                }
            }
            catch (Exception ex) when (ex is
                HttpRequestException or
                TaskCanceledException or
                JsonException)
            {
                throw new SslCommerzException(
                    "SSLCommerz could not be reached.", ex);
            }
        }

        private bool IsGatewayPage(string page)
        {
            return Uri.TryCreate(page, UriKind.Absolute, out var uri) &&
                (uri.Host == _settings.Address.Host &&
                    uri.Scheme == _settings.Address.Scheme ||
                 uri.Scheme == Uri.UriSchemeHttps &&
                    uri.Host.EndsWith(".sslcommerz.com",
                        StringComparison.OrdinalIgnoreCase));
        }

        private static SslCommerzPayment Read(JsonElement json)
        {
            decimal.TryParse(
                Text(json, "currency_amount"),
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out decimal amount);

            return new SslCommerzPayment
            {
                Status = Text(json, "status").ToUpperInvariant(),
                TransactionId = Text(json, "tran_id"),
                ValidationId = Text(json, "val_id"),
                Amount = amount,
                Currency = Text(json, "currency_type"),
                BankTransactionId = Text(json, "bank_tran_id"),
                CardType = Text(json, "card_type"),
                IsRisky = Text(json, "risk_level") == "1"
            };
        }

        private static string Text(JsonElement json, string name)
        {
            return json.TryGetProperty(name, out var value) &&
                value.ValueKind is JsonValueKind.String or
                    JsonValueKind.Number
                    ? value.ToString()
                    : string.Empty;
        }
    }
}
