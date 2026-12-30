#nullable enable
using System;
using System.Collections.Generic;

namespace UniQRScanner {
    public sealed class QrDeepLink {
        public string Raw { get; }
        public string Scheme { get; }
        public string Version { get; }
        public string Route { get; }
        public IReadOnlyList<string> Segments { get; }
        public IReadOnlyList<KeyValuePair<string, string>> Parameters { get; }

        internal QrDeepLink(string raw, string scheme, string version, string route, string[] segments,
                KeyValuePair<string, string>[] parameters) {
            Raw = raw;
            Scheme = scheme;
            Version = version;
            Route = route;
            Segments = Array.AsReadOnly(segments);
            Parameters = Array.AsReadOnly(parameters);
        }
    }

    public sealed class QrLinkParser {
        readonly string m_scheme;
        readonly string m_version;
        readonly string m_prefix;

        public QrLinkParser(string scheme, string version = "v1") {
            if (string.IsNullOrEmpty(scheme) || !Uri.CheckSchemeName(scheme))
                throw new ArgumentException("Invalid URI scheme.", nameof(scheme));
            if (!ValidRoute(version)) throw new ArgumentException("Invalid version.", nameof(version));
            m_scheme = scheme.ToLowerInvariant();
            m_version = version;
            m_prefix = m_scheme + "://" + version + "/";
        }

        internal static bool ValidRoute(string value) {
            if (string.IsNullOrEmpty(value)) return false;
            foreach (char c in value) {
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' ||
                      c >= '0' && c <= '9' || c == '-' || c == '_')) return false;
            }
            return true;
        }

        public bool TryParse(string? raw, out QrDeepLink? link) {
            link = null;
            if (raw == null || !raw.StartsWith(m_prefix, StringComparison.OrdinalIgnoreCase)
                || raw.IndexOf('#') >= 0 || !Uri.IsWellFormedUriString(raw, UriKind.Absolute)) return false;

            int query = raw.IndexOf('?');
            string path = raw.Substring(m_prefix.Length, (query < 0 ? raw.Length : query) - m_prefix.Length);
            var parts = path.Split('/');
            if (!ValidRoute(parts[0])) return false;
            var segments = new string[parts.Length - 1];
            for (int i = 1; i < parts.Length; i++) {
                string segment = Uri.UnescapeDataString(parts[i]);
                if (segment.Length == 0 || segment == "." || segment == ".." ||
                    segment.Contains('/') || segment.Contains('\\') || segment.Contains('\0')) return false;
                segments[i - 1] = segment;
            }

            var fields = query < 0 || query == raw.Length - 1
                ? Array.Empty<string>() : raw.Substring(query + 1).Split('&');
            var parameters = new KeyValuePair<string, string>[fields.Length];
            for (int i = 0; i < fields.Length; i++) {
                int sep = fields[i].IndexOf('=');
                string key = sep < 0 ? fields[i] : fields[i].Substring(0, sep);
                if (key.Length == 0) return false;
                string value = sep < 0 ? string.Empty : fields[i].Substring(sep + 1);
                parameters[i] = new KeyValuePair<string, string>(Uri.UnescapeDataString(key), Uri.UnescapeDataString(value));
            }
            link = new QrDeepLink(raw, m_scheme, m_version, parts[0], segments, parameters);
            return true;
        }

        public bool TryMatch(QrScanRequest request, string text, out QrScanResult result) {
            if (text == null) throw new ArgumentNullException(nameof(text));
            QrDeepLink? link = null;
            if (request.Scope != QrScanScope.Text) TryParse(text, out link);
            if (request.Scope == QrScanScope.DeepLink &&
                (link == null || request.Route != null && request.Route != link.Route)) {
                result = default;
                return false;
            }
            result = new QrScanResult(QrScanStatus.Success, text, link);
            return true;
        }
    }
}
