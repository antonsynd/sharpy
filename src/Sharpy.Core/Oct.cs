namespace Sharpy
{
    public static partial class Builtins
    {
        /// <summary>
        /// Return an octal string prefixed with "0o".
        /// </summary>
        /// <param name="x">The integer to convert</param>
        /// <returns>An octal string representation</returns>
        /// <example>
        /// <code>
        /// oct(8)      # "0o10"
        /// oct(-8)     # "-0o10"
        /// oct(0)      # "0o0"
        /// </code>
        /// </example>
        public static string Oct(int x)
        {
            return PyFormat.RadixText(x, 8, "0o");
        }

        /// <summary>
        /// Return an octal string prefixed with "0o" for long integers.
        /// </summary>
        /// <param name="x">The long integer to convert</param>
        /// <returns>An octal string representation</returns>
        public static string Oct(long x)
        {
            return PyFormat.RadixText(x, 8, "0o");
        }
    }
}
