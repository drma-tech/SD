using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SD.API.Core
{
    public interface IAppleJwtDecoder
    {
        AppleNotification DecodeServerNotification(string signedPayload, Apple config, string expectedEnvironment);
        AppleTransactionInfo DecodeTransaction(string signedTransactionInfo, string bundleId, string environment);
    }

    public class AppleJwtDecoder : IAppleJwtDecoder
    {
        private const string AppleRootCaG3Sha256 = "63343ABFB89A6A03EBB57E9B3F5FA7BE7C4F5C756F3017B3A8C488C3653E9179";
        private const string AppleReceiptSigningOid = "1.2.840.113635.100.6.11.1";
        private const string AppleWwdrIntermediateOid = "1.2.840.113635.100.6.2.1";

        public AppleNotification DecodeServerNotification(string signedPayload, Apple config, string expectedEnvironment)
        {
            var payloadJson = ValidateAndReadJwt(signedPayload);
            var notification = JsonSerializer.Deserialize<AppleNotification>(payloadJson) ?? throw new InvestigationException("Invalid AppleNotification JSON");

            ValidateApp(notification.Data.BundleId, notification.Data.Environment, config.BundleId, expectedEnvironment);

            return notification;
        }

        public AppleTransactionInfo DecodeTransaction(string signedTransactionInfo, string bundleId, string environment)
        {
            var payloadJson = ValidateAndReadJwt(signedTransactionInfo);
            var transaction = JsonSerializer.Deserialize<AppleTransactionInfo>(payloadJson) ?? throw new InvestigationException("Invalid AppleTransactionInfo JSON");

            ValidateApp(transaction.BundleId, transaction.Environment, bundleId, environment);

            return transaction;
        }

        private static void ValidateApp(string actualBundleId, string actualEnvironment, string? expectedBundleId, string expectedEnvironment)
        {
            if (!string.Equals(actualBundleId, expectedBundleId, StringComparison.OrdinalIgnoreCase))
                throw new InvestigationException("Invalid Apple bundle ID");

            if (!string.Equals(actualEnvironment, expectedEnvironment, StringComparison.OrdinalIgnoreCase))
                throw new InvestigationException("Invalid Apple environment");
        }

        private static string ValidateAndReadJwt(string jwt)
        {
            var token = new JwtSecurityToken(jwt);

            if (!token.Header.TryGetValue("x5c", out var x5cObj)) throw new InvestigationException("x5c missing");
            if (!string.Equals(token.Header.Alg, "ES256", StringComparison.Ordinal))
                throw new InvestigationException("Invalid JWT algorithm");

            var x5cList = (x5cObj as IEnumerable<object>)?.Select(x => x.ToString()).ToList() ?? throw new InvestigationException("Invalid x5c");
            if (x5cList.Count != 3) throw new InvestigationException("Invalid Apple certificate chain");

            var certificates = x5cList.Select(x => X509CertificateLoader.LoadCertificate(Convert.FromBase64String(x!))).ToList();

            try
            {
                var leaf = certificates[0];
                var intermediate = certificates[1];
                var root = certificates[^1];

                if (!HasCertificateExtension(leaf, AppleReceiptSigningOid))
                    throw new InvestigationException("Apple leaf certificate is not authorized for App Store receipt signing");

                if (!HasCertificateExtension(intermediate, AppleWwdrIntermediateOid))
                    throw new InvestigationException("Apple intermediate certificate is not an Apple WWDR certificate");

                if (!string.Equals(root.GetCertHashString(HashAlgorithmName.SHA256), AppleRootCaG3Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvestigationException("Certificate chain is not rooted in Apple Root CA G3");

                using var chain = new X509Chain();
                chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                chain.ChainPolicy.CustomTrustStore.Add(root);
                chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                chain.ChainPolicy.ExtraStore.Add(intermediate);

                if (!chain.Build(leaf))
                    throw new InvestigationException("Invalid Apple certificate chain");

                using var ecdsa = leaf.GetECDsaPublicKey() ?? throw new InvestigationException("Not an ES256 certificate");

                var parts = jwt.Split('.');
                if (parts.Length != 3) throw new InvestigationException("Invalid JWT");

                var message = Encoding.UTF8.GetBytes(parts[0] + "." + parts[1]);
                var signature = Base64UrlDecode(parts[2]);

                if (!ecdsa.VerifyData(message, signature, HashAlgorithmName.SHA256))
                    throw new InvestigationException("Invalid signature");

                var payload = Base64UrlDecode(parts[1]);
                return Encoding.UTF8.GetString(payload);
            }
            finally
            {
                foreach (var certificate in certificates)
                {
                    certificate.Dispose();
                }
            }
        }

        private static bool HasCertificateExtension(X509Certificate2 certificate, string oid)
        {
            return certificate.Extensions
                .Cast<X509Extension>()
                .Any(extension => string.Equals(extension.Oid?.Value, oid, StringComparison.Ordinal));
        }

        private static byte[] Base64UrlDecode(string input)
        {
            string s = input.Replace('-', '+').Replace('_', '/');
            switch (s.Length % 4)
            {
                case 2: s += "=="; break;
                case 3: s += "="; break;
            }
            return Convert.FromBase64String(s);
        }
    }

    public class AppleNotification
    {
        [JsonPropertyName("notificationType")]
        public string NotificationType { get; set; } = "";

        [JsonPropertyName("subtype")]
        public string? Subtype { get; set; }

        [JsonPropertyName("data")]
        public AppleNotificationData Data { get; set; } = new();
    }

    public class AppleNotificationData
    {
        [JsonPropertyName("appAppleId")]
        public long AppAppleId { get; set; }

        [JsonPropertyName("bundleId")]
        public string BundleId { get; set; } = "";

        [JsonPropertyName("environment")]
        public string Environment { get; set; } = "";

        [JsonPropertyName("signedTransactionInfo")]
        public string SignedTransactionInfo { get; set; } = "";

        [JsonPropertyName("signedRenewalInfo")]
        public string? SignedRenewalInfo { get; set; }
    }

    public class AppleTransactionInfo
    {
        [JsonPropertyName("bundleId")]
        public string BundleId { get; set; } = "";

        [JsonPropertyName("environment")]
        public string Environment { get; set; } = "";

        [JsonPropertyName("originalTransactionId")]
        public string OriginalTransactionId { get; set; } = "";

        [JsonPropertyName("transactionId")]
        public string TransactionId { get; set; } = "";

        [JsonPropertyName("productId")]
        public string ProductId { get; set; } = "";

        [JsonPropertyName("expiresDate")]
        public long ExpiresDate { get; set; }

        [JsonPropertyName("purchaseDate")]
        public long PurchaseDate { get; set; }

        [JsonPropertyName("signedDate")]
        public long SignedDate { get; set; }
    }
}
