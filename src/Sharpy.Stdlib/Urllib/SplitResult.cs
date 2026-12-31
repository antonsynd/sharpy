using System;

namespace Sharpy
{
    /// <summary>
    /// Result of <see cref="UrllibModule.Urlsplit"/>. Contains five components of a
    /// parsed URL: scheme, netloc, path, query, and fragment (no params).
    /// </summary>
    [SharpyModuleType("urllib")]
    public sealed class SplitResult : IEquatable<SplitResult>
    {
        /// <summary>URL scheme specifier (e.g. "https").</summary>
        public string Scheme { get; }

        /// <summary>Network location part (e.g. "user:pass@host:8080").</summary>
        public string Netloc { get; }

        /// <summary>Hierarchical path (e.g. "/index.html").</summary>
        public string Path { get; }

        /// <summary>Query component (text after '?').</summary>
        public string Query { get; }

        /// <summary>Fragment identifier (text after '#').</summary>
        public string Fragment { get; }

        /// <summary>Lowercase hostname extracted from <see cref="Netloc"/>, or null.</summary>
        public string? Hostname => NetlocParts.Hostname(Netloc);

        /// <summary>Port number extracted from <see cref="Netloc"/>, or null.</summary>
        public int? Port => NetlocParts.Port(Netloc);

        /// <summary>Username extracted from <see cref="Netloc"/>, or null.</summary>
        public string? Username => NetlocParts.Username(Netloc);

        /// <summary>Password extracted from <see cref="Netloc"/>, or null.</summary>
        public string? Password => NetlocParts.Password(Netloc);

        /// <summary>Create a SplitResult from the five URL components.</summary>
        public SplitResult(string scheme, string netloc, string path, string query, string fragment)
        {
            Scheme = scheme;
            Netloc = netloc;
            Path = path;
            Query = query;
            Fragment = fragment;
        }

        /// <summary>Reassemble the URL from its components.</summary>
        public string Geturl()
        {
            return UrllibModule.Urlunsplit(this);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return "SplitResult(scheme='" + Scheme + "', netloc='" + Netloc +
                   "', path='" + Path + "', query='" + Query +
                   "', fragment='" + Fragment + "')";
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is SplitResult other && Equals(other);
        }

        /// <inheritdoc />
        public bool Equals(SplitResult? other)
        {
            if (other is null)
            {
                return false;
            }

            return Scheme == other.Scheme &&
                   Netloc == other.Netloc &&
                   Path == other.Path &&
                   Query == other.Query &&
                   Fragment == other.Fragment;
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
#if NET10_0_OR_GREATER
            return HashCode.Combine(Scheme, Netloc, Path, Query, Fragment);
#else
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + (Scheme?.GetHashCode() ?? 0);
                hash = hash * 31 + (Netloc?.GetHashCode() ?? 0);
                hash = hash * 31 + (Path?.GetHashCode() ?? 0);
                hash = hash * 31 + (Query?.GetHashCode() ?? 0);
                hash = hash * 31 + (Fragment?.GetHashCode() ?? 0);
                return hash;
            }
#endif
        }
    }
}
