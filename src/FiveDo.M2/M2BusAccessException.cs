using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// Thrown when an M2 bus or memory access is unmapped, out of range, or crosses a region boundary.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "UnusedAutoPropertyAccessor.Global",
    Justification = "Public bus-access diagnostic API consumed by callers and tests.")]
public sealed class M2BusAccessException : EmulationException
{
    /// <summary>Initializes a new instance of the <see cref="M2BusAccessException"/> class.</summary>
    public M2BusAccessException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="M2BusAccessException"/> class.</summary>
    /// <param name="message">The error message.</param>
    public M2BusAccessException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="M2BusAccessException"/> class.</summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The exception that caused this error.</param>
    public M2BusAccessException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="M2BusAccessException"/> class.</summary>
    /// <param name="address">Address or offset of the failed access.</param>
    /// <param name="width">Access width in bytes.</param>
    /// <param name="message">The error message.</param>
    public M2BusAccessException(uint address, int width, string message)
        : base(message)
    {
        Address = address;
        Width = width;
    }

    /// <summary>Gets the address or offset of the failed access.</summary>
    public uint Address { get; }

    /// <summary>Gets the access width in bytes.</summary>
    public int Width { get; }
}
