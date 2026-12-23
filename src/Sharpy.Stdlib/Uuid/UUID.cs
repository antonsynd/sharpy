using System;

namespace Sharpy
{
    /// <summary>Represents a UUID value with Python uuid.UUID-style properties.</summary>
    [SharpyModuleType("uuid")]
    public sealed class UUID : IEquatable<UUID>, IComparable<UUID>
    {
        private readonly Guid _guid;

        /// <summary>Initialize a UUID from its string representation.</summary>
        public UUID(string hex)
        {
            if (hex == null)
            {
                throw new ValueError("UUID string must not be null");
            }

            if (!Guid.TryParse(hex, out var guid))
            {
                throw new ValueError("badly formed hexadecimal UUID string: '" + hex + "'");
            }

            _guid = guid;
        }

        internal UUID(Guid guid)
        {
            _guid = guid;
        }

        /// <summary>Get the UUID as 32 lowercase hexadecimal digits.</summary>
        public string Hex => _guid.ToString("N");

        /// <summary>Get the leading 64 bits of the UUID as an integer.</summary>
        public long Int
        {
            get
            {
                var bytes = ToRfc4122Bytes();
                long result = 0;
                for (int i = 0; i < 8; i++)
                {
                    result = (result << 8) | bytes[i];
                }

                return result;
            }
        }

        /// <summary>Get the UUID as 16 RFC 4122 bytes.</summary>
        public Bytes UuidBytes
        {
            get
            {
                return new Bytes(ToRfc4122Bytes());
            }
        }

        /// <summary>Get the UUID version number.</summary>
        public int Version
        {
            get
            {
                var bytes = ToRfc4122Bytes();
                return (bytes[6] >> 4) & 0x0F;
            }
        }

        /// <summary>Get the UUID variant description.</summary>
        public string Variant
        {
            get
            {
                var bytes = ToRfc4122Bytes();
                int highBits = (bytes[8] >> 4) & 0x0F;
                if ((highBits & 0x08) == 0)
                {
                    return "reserved for NCS compatibility";
                }

                if ((highBits & 0x0C) == 0x08)
                {
                    return "specified in RFC 4122";
                }

                if ((highBits & 0x0E) == 0x0C)
                {
                    return "reserved for Microsoft compatibility";
                }

                return "reserved for future definition";
            }
        }

        /// <summary>Get the UUID as a URN string.</summary>
        public string Urn => "urn:uuid:" + ToString();

        /// <summary>Get the low 32 bits of the time field.</summary>
        public long TimeLow
        {
            get
            {
                var bytes = ToRfc4122Bytes();
                return ((long)bytes[0] << 24) | ((long)bytes[1] << 16) | ((long)bytes[2] << 8) | bytes[3];
            }
        }

        /// <summary>Get the middle 16 bits of the time field.</summary>
        public int TimeMid
        {
            get
            {
                var bytes = ToRfc4122Bytes();
                return (bytes[4] << 8) | bytes[5];
            }
        }

        /// <summary>Get the high time field including the version bits.</summary>
        public int TimeHiVersion
        {
            get
            {
                var bytes = ToRfc4122Bytes();
                return (bytes[6] << 8) | bytes[7];
            }
        }

        /// <summary>Get the high clock sequence byte including the variant bits.</summary>
        public int ClockSeqHiVariant
        {
            get
            {
                var bytes = ToRfc4122Bytes();
                return bytes[8];
            }
        }

        /// <summary>Get the low clock sequence byte.</summary>
        public int ClockSeqLow
        {
            get
            {
                var bytes = ToRfc4122Bytes();
                return bytes[9];
            }
        }

        /// <summary>Get the 48-bit node value.</summary>
        public long Node
        {
            get
            {
                var bytes = ToRfc4122Bytes();
                return ((long)bytes[10] << 40) | ((long)bytes[11] << 32) |
                       ((long)bytes[12] << 24) | ((long)bytes[13] << 16) |
                       ((long)bytes[14] << 8) | bytes[15];
            }
        }

        /// <summary>Return the canonical hexadecimal string representation of the UUID.</summary>
        public override string ToString()
        {
            return _guid.ToString("D");
        }

        /// <summary>Return a hash code for this UUID.</summary>
        public override int GetHashCode()
        {
            return _guid.GetHashCode();
        }

        /// <summary>Determine whether this UUID equals another object.</summary>
        public override bool Equals(object? obj)
        {
            return obj is UUID other && _guid.Equals(other._guid);
        }

        /// <summary>Determine whether this UUID equals another UUID.</summary>
        public bool Equals(UUID? other)
        {
            return other != null && _guid.Equals(other._guid);
        }

        /// <summary>Compare this UUID to another UUID.</summary>
        public int CompareTo(UUID? other)
        {
            if (other == null)
            {
                return 1;
            }

            return _guid.CompareTo(other._guid);
        }

        internal byte[] ToRfc4122Bytes() => SwapGuidByteOrder(_guid.ToByteArray());

        internal static UUID FromRfc4122Bytes(byte[] rfc4122Bytes)
        {
            if (rfc4122Bytes.Length != 16)
            {
                throw new ValueError("exactly 16 bytes required");
            }

            return new UUID(new Guid(SwapGuidByteOrder(rfc4122Bytes)));
        }

        /// <summary>
        /// Converts 16 bytes between the <see cref="Guid"/> and RFC 4122 byte orders, in either
        /// direction: the first three fields are little-endian in a Guid and big-endian in RFC 4122.
        /// </summary>
        private static byte[] SwapGuidByteOrder(byte[] source)
        {
            var swapped = new byte[16];
            swapped[0] = source[3];
            swapped[1] = source[2];
            swapped[2] = source[1];
            swapped[3] = source[0];
            swapped[4] = source[5];
            swapped[5] = source[4];
            swapped[6] = source[7];
            swapped[7] = source[6];
            Array.Copy(source, 8, swapped, 8, 8);
            return swapped;
        }
    }
}
