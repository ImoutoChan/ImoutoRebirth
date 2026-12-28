namespace ImoutoRebirth.Lamia.Application.Services;

public class ExtractionActivity
{
    private int _active;

    public bool IsParsing => Volatile.Read(ref _active) > 0;

    public async Task Track(Func<Task> extract)
    {
        Interlocked.Increment(ref _active);

        try
        {
            await extract();
        }
        finally
        {
            Interlocked.Decrement(ref _active);
        }
    }
}
