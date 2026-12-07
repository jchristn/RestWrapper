namespace Test.Shared
{
    using System;

    /// <summary>
    /// Raised by the shared test assertions when an expectation is not met.
    /// Deliberately not derived from InvalidOperationException, so a failed AssertThrows of that type cannot be swallowed by its own catch block.
    /// </summary>
    public class AssertionFailedException : Exception
    {
        /// <summary>
        /// Instantiate the exception.
        /// </summary>
        /// <param name="message">Failure description.</param>
        public AssertionFailedException(string message) : base(message)
        {
        }
    }
}
