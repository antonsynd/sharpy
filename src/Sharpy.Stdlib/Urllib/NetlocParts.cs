namespace Sharpy
{
    /// <summary>
    /// Splits a URL's network location ("user:pass@host:8080") into its parts, for
    /// <see cref="ParseResult"/> and <see cref="SplitResult"/>.
    /// </summary>
    internal static class NetlocParts
    {
        internal static string? Hostname(string netloc)
        {
            if (string.IsNullOrEmpty(netloc))
            {
                return null;
            }

            string host = StripUserinfo(netloc);

            // Handle IPv6 brackets before port stripping
            if (host.StartsWith("["))
            {
                int closeBracket = host.IndexOf(']');
                if (closeBracket >= 0)
                {
                    host = host.Substring(1, closeBracket - 1);
                }
            }
            else
            {
                // Strip port (only for non-IPv6)
                int colonIdx = host.LastIndexOf(':');
                if (colonIdx >= 0)
                {
                    host = host.Substring(0, colonIdx);
                }
            }

            return host.Length > 0 ? host.ToLowerInvariant() : null;
        }

        internal static int? Port(string netloc)
        {
            if (string.IsNullOrEmpty(netloc))
            {
                return null;
            }

            string host = StripUserinfo(netloc);

            // For IPv6, port is after the closing bracket
            if (host.StartsWith("["))
            {
                int closeBracket = host.IndexOf(']');
                if (closeBracket >= 0 && closeBracket + 1 < host.Length && host[closeBracket + 1] == ':')
                {
                    string portStr = host.Substring(closeBracket + 2);
                    if (int.TryParse(portStr, out int port) && port >= 0 && port <= 65535)
                    {
                        return port;
                    }
                }

                return null;
            }

            int colonIdx = host.LastIndexOf(':');
            if (colonIdx >= 0)
            {
                string portStr = host.Substring(colonIdx + 1);
                if (int.TryParse(portStr, out int port) && port >= 0 && port <= 65535)
                {
                    return port;
                }
            }

            return null;
        }

        internal static string? Username(string netloc)
        {
            if (string.IsNullOrEmpty(netloc))
            {
                return null;
            }

            int atIdx = netloc.LastIndexOf('@');
            if (atIdx < 0)
            {
                return null;
            }

            string userinfo = netloc.Substring(0, atIdx);
            int colonIdx = userinfo.IndexOf(':');
            return colonIdx >= 0 ? userinfo.Substring(0, colonIdx) : userinfo;
        }

        internal static string? Password(string netloc)
        {
            if (string.IsNullOrEmpty(netloc))
            {
                return null;
            }

            int atIdx = netloc.LastIndexOf('@');
            if (atIdx < 0)
            {
                return null;
            }

            string userinfo = netloc.Substring(0, atIdx);
            int colonIdx = userinfo.IndexOf(':');
            return colonIdx >= 0 ? userinfo.Substring(colonIdx + 1) : null;
        }

        private static string StripUserinfo(string netloc)
        {
            int atIdx = netloc.LastIndexOf('@');
            return atIdx >= 0 ? netloc.Substring(atIdx + 1) : netloc;
        }
    }
}
