using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CoffeeCodex.Infrastructure.ReadModels;

/// <summary>Remembers whose cups changed until their ratings, prices and counts are worked out.</summary>
internal sealed class MemberChanges(QueueClient queue)
{
    /// <summary>The message is sent just before the save, and must not be handled before it.</summary>
    internal TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(5);

    public Task SendAsync(Guid profileId, CancellationToken cancellationToken) =>
        queue.SendMessageAsync(profileId.ToString(), Delay, cancellationToken: cancellationToken);
}

internal sealed class ReadModelWorker(
    QueueClient queue,
    ReadModelBuilder readModels,
    NightlyJob nightly,
    ILogger<ReadModelWorker> logger) : BackgroundService
{
    private const int MaxTries = 10;

    /// <summary>Another copy of the API takes over messages that were not finished by then.</summary>
    private static readonly TimeSpan TimeToFinish = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hourlyAt = DateTimeOffset.MinValue;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        do
        {
            try
            {
                while (await HandleAsync(stoppingToken) > 0)
                {
                }

                if (DateTimeOffset.UtcNow - hourlyAt > TimeSpan.FromHours(1))
                {
                    // Prices stop after a year, without anyone logging a cup.
                    await readModels.PublishAsync(stoppingToken);
                    await nightly.RunIfDueAsync(stoppingToken);
                    hourlyAt = DateTimeOffset.UtcNow;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Ratings, prices and counts were not updated. Trying again soon.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Returns how many messages there were.</summary>
    internal async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        QueueMessage[] messages = await queue.ReceiveMessagesAsync(queue.MaxPeekableMessages, TimeToFinish, cancellationToken);
        if (messages.Length == 0)
        {
            return 0;
        }

        var done = new List<QueueMessage>();
        foreach (var person in messages.GroupBy(message => message.Body.ToString()))
        {
            try
            {
                await readModels.UpdateMemberAsync(Guid.Parse(person.Key), cancellationToken);
                done.AddRange(person);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "The cups of profile {ProfileId} were not counted.", person.Key);
                done.AddRange(person.Where(message => message.DequeueCount >= MaxTries));
            }
        }

        await readModels.PublishAsync(cancellationToken);
        foreach (var message in done)
        {
            await queue.DeleteMessageAsync(message.MessageId, message.PopReceipt, cancellationToken);
        }

        return messages.Length;
    }
}
