using System;

namespace Sharpy
{
    /// <summary>
    /// Slicing operations for Bytes.
    /// </summary>
    public readonly partial struct Bytes
    {
        /// <summary>
        /// Returns a slice of the bytes using Python-style slice semantics.
        /// </summary>
        public Bytes Slice(int? start, int? stop, int? step)
        {
            var s = new Slice(start, stop, step);

            if (s.step == 0)
            {
                throw new ValueError("slice step cannot be zero");
            }

            if (s.step < 0)
            {
                return SliceNegativeStep(s);
            }

            return SlicePositiveStep(s);
        }

        private Bytes SlicePositiveStep(Slice s)
        {
            var (nStart, nEnd) = Sharpy.Slice.Normalize(s.start, s.end, _data.Length);

            if (nStart >= nEnd)
            {
                return Bytes.Wrap(Array.Empty<byte>());
            }

            if (s.step == 1)
            {
                var result = new byte[nEnd - nStart];
                Array.Copy(_data, nStart, result, 0, result.Length);
                return Bytes.Wrap(result);
            }

            int count = 0;
            for (int i = nStart; i < nEnd; i += s.step)
            {
                count++;
            }

            var data = new byte[count];
            int idx = 0;
            for (int i = nStart; i < nEnd; i += s.step)
            {
                data[idx++] = _data[i];
            }

            return Bytes.Wrap(data);
        }

        private Bytes SliceNegativeStep(Slice s)
        {
            var (nStart, nEnd) = Sharpy.Slice.NormalizeForNegativeStep(s.start, s.end, _data.Length);

            if (nStart <= nEnd)
            {
                return Bytes.Wrap(Array.Empty<byte>());
            }

            int count = 0;
            for (int i = nStart; i > nEnd; i += s.step)
            {
                count++;
            }

            var data = new byte[count];
            int idx = 0;
            for (int i = nStart; i > nEnd; i += s.step)
            {
                data[idx++] = _data[i];
            }

            return Bytes.Wrap(data);
        }
    }
}
