namespace NNA.Engineering.TeamFloor.Application.Common.Exceptions;

/// <summary>The factories' keys could not be read. The message names the failure, never a key.</summary>
public sealed class FactoryKeysException : Exception
{
    public FactoryKeysException()
        : base("the factory keys could not be read")
    {
    }

    public FactoryKeysException(string message)
        : base(message)
    {
    }

    public FactoryKeysException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
