using System;
using System.IO;

namespace Sharpy
{
    /// <summary>
    /// Raised when an operation or function receives an argument of inappropriate type.
    /// Equivalent to Python's <c>TypeError</c>.
    /// </summary>
    public class TypeError : Exception
    {
        /// <summary>Create a TypeError with the specified message.</summary>
        public TypeError(string message) : base(message)
        {
        }

        /// <summary>Create a TypeError with the specified message and inner exception.</summary>
        public TypeError(string message, Exception innerException) : base(message, innerException)
        {
        }

        /// <summary>
        /// CPython's rich-comparison refusal, <c>'&lt;' not supported between instances of 'A' and
        /// 'B'</c>, naming both operands' python types in python's operand order. The only
        /// spelling: a one-type form cannot name the operands python names (#2035, #2085).
        /// </summary>
        internal static TypeError OpNotSupported(string op, object? left, object? right)
        {
            return new TypeError(
                $"'{op}' not supported between instances of '{PyFormat.PyTypeName(left)}' and '{PyFormat.PyTypeName(right)}'");
        }

        /// <summary>
        /// CPython's binary-operator refusal, <c>unsupported operand type(s) for +: 'NoneType' and
        /// 'list'</c> (#2035).
        /// </summary>
        internal static TypeError UnsupportedOperand(string op, object? left, object? right)
        {
            return new TypeError(
                $"unsupported operand type(s) for {op}: '{PyFormat.PyTypeName(left)}' and '{PyFormat.PyTypeName(right)}'");
        }

        internal static TypeError IsNotInterface(string type, string @interface)
        {
            return new TypeError($"'{type}' object is not {@interface}");
        }

        /// <summary>Refuse a null iterable the way CPython refuses <c>None</c>.</summary>
        internal static void RequireIterable(object? value)
        {
            if (value is null)
            {
                throw IsNotInterface("NoneType", "iterable");
            }
        }

        internal static TypeError ArgNone(string method, string arg)
        {
            return new TypeError($"{method}() {arg} argument cannot be None");
        }

        internal static TypeError CanOnlyNot(string verb, string typeA, string notType, string preposition, string typeB)
        {
            return new TypeError($"can only {verb} {typeA} (not \"{notType}\") {preposition} {typeB}");
        }
    }

    /// <summary>
    /// Raised when an <c>assert</c> statement's condition is false. Equivalent to Python's
    /// <c>AssertionError</c>. Outside <c>@test</c> functions the compiler lowers
    /// <c>assert cond, msg</c> to <c>if (!cond) throw new AssertionError(msg)</c> (#1070);
    /// inside <c>@test</c> functions asserts lower to xUnit assertions instead.
    /// </summary>
    public class AssertionError : Exception
    {
        /// <summary>Create an AssertionError with an empty message (bare <c>assert cond</c>).</summary>
        public AssertionError() : base(string.Empty)
        {
        }

        /// <summary>Create an AssertionError with the specified message (<c>assert cond, msg</c>).</summary>
        public AssertionError(string message) : base(message)
        {
        }

        /// <summary>Create an AssertionError with the specified message and inner exception.</summary>
        public AssertionError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Raised when an operation or function receives an argument with the right type but inappropriate value.
    /// Equivalent to Python's <c>ValueError</c>.
    /// </summary>
    public class ValueError : Exception
    {
        /// <summary>Create a ValueError with the specified message.</summary>
        public ValueError(string message) : base(message)
        {
        }

        /// <summary>Create a ValueError with the specified message and inner exception.</summary>
        public ValueError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Raised when an error is detected that doesn't fall into other categories.
    /// Equivalent to Python's <c>RuntimeError</c>.
    /// </summary>
    public class RuntimeError : Exception
    {
        /// <summary>Create a RuntimeError with the specified message.</summary>
        public RuntimeError(string message) : base(message)
        {
        }

        /// <summary>Create a RuntimeError with the specified message and inner exception.</summary>
        public RuntimeError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Raised when an abstract method requires a derived class to override it.
    /// Equivalent to Python's <c>NotImplementedError</c>, a <see cref="RuntimeError"/> subclass
    /// as in CPython, so <c>except RuntimeError</c> catches it (#2124).
    /// </summary>
    public class NotImplementedError : RuntimeError
    {
        /// <summary>Create a NotImplementedError with the specified message.</summary>
        public NotImplementedError(string message) : base(message)
        {
        }

        /// <summary>Create a NotImplementedError with the specified message and inner exception.</summary>
        public NotImplementedError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Raised when an attribute reference or assignment fails.
    /// Equivalent to Python's <c>AttributeError</c>.
    /// </summary>
    public class AttributeError : Exception
    {
        /// <summary>Create an AttributeError with the specified message.</summary>
        public AttributeError(string message) : base(message)
        {
        }

        /// <summary>Create an AttributeError with the specified message and inner exception.</summary>
        public AttributeError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Base class for arithmetic errors. Equivalent to Python's <c>ArithmeticError</c>,
    /// which parents <c>ZeroDivisionError</c>, <c>OverflowError</c>, and (via
    /// <c>decimal.DecimalException</c>) <c>InvalidOperation</c>. Catching
    /// <c>ArithmeticError</c> catches all three.
    /// </summary>
    public class ArithmeticError : Exception
    {
        /// <summary>Create an ArithmeticError with the specified message.</summary>
        public ArithmeticError(string message) : base(message)
        {
        }

        /// <summary>Create an ArithmeticError with the specified message and inner exception.</summary>
        public ArithmeticError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Raised when an arithmetic operation is undefined for its operands — currently
    /// decimal modulo by zero. Mirrors CPython's <c>decimal.InvalidOperation</c>, which
    /// <c>Decimal(7) % Decimal(0)</c> raises (NOT <c>ZeroDivisionError</c>).
    /// <para>
    /// CPython's MRO inserts a <c>DecimalException</c> layer
    /// (<c>InvalidOperation → DecimalException → ArithmeticError</c>); Sharpy deliberately
    /// omits it: there is exactly one decimal exception and no <c>decimal</c> module
    /// namespace to anchor the layer, so it would add surface without adding catchability.
    /// Both observable CPython contracts — <c>except InvalidOperation</c> and
    /// <c>except ArithmeticError</c> — hold without it.
    /// </para>
    /// <para>
    /// Decimal floor division by zero raises <see cref="ZeroDivisionError"/> instead,
    /// matching CPython's <c>decimal.DivisionByZero</c> (a <c>ZeroDivisionError</c>
    /// subclass). <c>InvalidOperation</c> is deliberately NOT a <c>ZeroDivisionError</c>,
    /// so <c>except ZeroDivisionError</c> does not catch decimal modulo by zero.
    /// </para>
    /// </summary>
    public class InvalidOperation : ArithmeticError
    {
        /// <summary>Create an InvalidOperation with the specified message.</summary>
        public InvalidOperation(string message) : base(message)
        {
        }

        /// <summary>Create an InvalidOperation with the specified message and inner exception.</summary>
        public InvalidOperation(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Raised when the second argument of a division or modulo operation is zero.
    /// Equivalent to Python's <c>ZeroDivisionError</c>.
    /// </summary>
    public class ZeroDivisionError : ArithmeticError
    {
        /// <summary>Create a ZeroDivisionError with the specified message.</summary>
        public ZeroDivisionError(string message) : base(message)
        {
        }

        /// <summary>Create a ZeroDivisionError with the specified message and inner exception.</summary>
        public ZeroDivisionError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Raised when the result of an arithmetic operation is too large to be represented.
    /// Equivalent to Python's <c>OverflowError</c>.
    /// </summary>
    public class OverflowError : ArithmeticError
    {
        /// <summary>Create an OverflowError with the specified message.</summary>
        public OverflowError(string message) : base(message)
        {
        }

        /// <summary>Create an OverflowError with the specified message and inner exception.</summary>
        public OverflowError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Raised when a system function returns a system-related error, including I/O failures.
    /// Equivalent to Python's <c>OSError</c>. Python 3's <c>IOError</c> is the same class
    /// (<c>IOError is OSError</c>), so the Sharpy name <c>IOError</c> resolves to this type.
    /// Derives from <c>System.IO.IOException</c>, so .NET code catching <c>IOException</c> sees it
    /// and every subclass (#2124).
    /// </summary>
    public class OSError : IOException
    {
        /// <summary>Create an OSError with the specified message.</summary>
        public OSError(string message) : base(message)
        {
        }

        /// <summary>Create an OSError with the specified message and inner exception.</summary>
        public OSError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Raised when a file or directory is requested but not found.
    /// Equivalent to Python's <c>FileNotFoundError</c>.
    /// </summary>
    public class FileNotFoundError : OSError
    {
        /// <summary>Create a FileNotFoundError with the specified message.</summary>
        public FileNotFoundError(string message) : base(message)
        {
        }

        /// <summary>Create a FileNotFoundError with the specified message and inner exception.</summary>
        public FileNotFoundError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Lookup error exception: the base class of <see cref="KeyError"/> and
    /// <see cref="IndexError"/>, as in CPython, so <c>except LookupError</c> catches both (#2124);
    /// also raised directly for codec/encoding lookup failures.
    /// </summary>
    public class LookupError : Exception
    {
        /// <summary>For a subclass that renders its own message (<see cref="KeyError"/>).</summary>
        protected LookupError() : base()
        {
        }

        /// <summary>Create a LookupError with the specified message.</summary>
        public LookupError(string message) : base(message)
        {
        }

        /// <summary>Create a LookupError with the specified message and inner exception.</summary>
        public LookupError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// File exists error — raised when trying to create a file that already exists.
    /// </summary>
    public class FileExistsError : OSError
    {
        /// <summary>Create a FileExistsError with the specified message.</summary>
        public FileExistsError(string message) : base(message)
        {
        }

        /// <summary>Create a FileExistsError with the specified message and inner exception.</summary>
        public FileExistsError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Permission error — raised when an operation lacks sufficient access rights.
    /// </summary>
    public class PermissionError : OSError
    {
        /// <summary>Create a PermissionError with the specified message.</summary>
        public PermissionError(string message) : base(message)
        {
        }

        /// <summary>Create a PermissionError with the specified message and inner exception.</summary>
        public PermissionError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Is a directory error — raised when a file operation is attempted on a directory.
    /// </summary>
    public class IsADirectoryError : OSError
    {
        /// <summary>Create an IsADirectoryError with the specified message.</summary>
        public IsADirectoryError(string message) : base(message)
        {
        }

        /// <summary>Create an IsADirectoryError with the specified message and inner exception.</summary>
        public IsADirectoryError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Not a directory error — raised when a directory operation is attempted on something that
    /// is not a directory, or when a path component that must be a directory is a file.
    /// Equivalent to Python's <c>NotADirectoryError</c>.
    /// </summary>
    public class NotADirectoryError : OSError
    {
        /// <summary>Create a NotADirectoryError with the specified message.</summary>
        public NotADirectoryError(string message) : base(message)
        {
        }

        /// <summary>Create a NotADirectoryError with the specified message and inner exception.</summary>
        public NotADirectoryError(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Raised when argument parsing fails.
    /// </summary>
    public class ArgumentError : Exception
    {
        /// <summary>Create an ArgumentError with the specified message.</summary>
        public ArgumentError(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// Raised to signal program exit (e.g., after --help). CPython roots it at <c>BaseException</c>;
    /// here it is a <see cref="System.Exception"/> (no BaseException), which the marker records.
    /// </summary>
    [PythonBaseException]
    public class SystemExit : Exception
    {
        /// <summary>The exit code.</summary>
        public int Code { get; }

        /// <summary>Create a SystemExit with the specified exit code.</summary>
        public SystemExit(int code) : base("SystemExit: " + code)
        {
            Code = code;
        }
    }

    /// <summary>
    /// Raised when a local variable is read before it has been assigned. Equivalent to Python's
    /// <c>UnboundLocalError</c>. The compiler emits a runtime check for a local whose assignment
    /// can be suppressed by a <c>with</c> block (#1839): a read reachable only through the
    /// suppression edge is checked, not refused, so the program matches Python at runtime.
    /// A <see cref="NameError"/> subclass as in CPython, so <c>except NameError</c> catches it (#2124).
    /// </summary>
    public class UnboundLocalError : NameError
    {
        /// <summary>Create an UnboundLocalError with an explicit message.</summary>
        public UnboundLocalError(string message) : base(message)
        {
        }

        /// <summary>
        /// Create an UnboundLocalError naming the unset variable, with Python 3.12's exact wording:
        /// <c>cannot access local variable '{name}' where it is not associated with a value</c>.
        /// </summary>
        public static UnboundLocalError ForName(string name)
        {
            return new UnboundLocalError(
                "cannot access local variable '" + name + "' where it is not associated with a value");
        }
    }
}
