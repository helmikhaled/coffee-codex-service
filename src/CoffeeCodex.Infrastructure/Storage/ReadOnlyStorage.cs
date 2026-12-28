using Azure.Core;
using Azure.Core.Pipeline;

namespace CoffeeCodex.Infrastructure.Storage;

/// <summary>Lets a developer look at the live data without any chance to change it: nothing but reading leaves the computer.</summary>
internal sealed class ReadOnlyStorage : HttpPipelineSynchronousPolicy
{
    public override void OnSendingRequest(HttpMessage message)
    {
        if (message.Request.Method != RequestMethod.Get && message.Request.Method != RequestMethod.Head)
        {
            throw new InvalidOperationException("The storage is read-only here, because 'Storage:ReadOnly' is set.");
        }
    }
}
