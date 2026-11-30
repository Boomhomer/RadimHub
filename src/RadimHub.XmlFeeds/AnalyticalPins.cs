namespace RadimHub.XmlFeeds;

internal sealed class AnalyticalPins
{
    private readonly CancellationTokenSource stopping=new(), expired=new();
    private readonly Task renewal;
    internal IndexSearch Search {get;}
    internal CancellationToken Expiration=>expired.Token;
    internal bool Expired=>expired.IsCancellationRequested || Search.LeaseExpired;

    internal AnalyticalPins(IndexSearch search,TimeSpan lease,TimeSpan interval)
    {
        Search=search;
        renewal=Task.Run(async ()=>
        {
            using var timer=new PeriodicTimer(interval);
            try
            {
                while(await timer.WaitForNextTickAsync(stopping.Token).ConfigureAwait(false))
                {
                    while(!Search.TryRenew(lease,stopping.Token))
                    {
                        if(Search.LeaseExpired) throw new InvalidOperationException("SearchExpiredRepeatSearch");
                        await Task.Delay(250,stopping.Token).ConfigureAwait(false);
                    }
                }
            }
            catch(OperationCanceledException) when(stopping.IsCancellationRequested) { }
            catch(Exception) {await expired.CancelAsync().ConfigureAwait(false);}
        });
    }

    internal async Task Release()
    {
        await stopping.CancelAsync().ConfigureAwait(false);
        await renewal.ConfigureAwait(false);
        await Task.Run(Search.Dispose).ConfigureAwait(false);
        stopping.Dispose();
    }
}
