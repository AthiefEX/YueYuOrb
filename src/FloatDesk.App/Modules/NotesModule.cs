using FloatDesk.App.Views;
using FloatDesk.Infrastructure.Notes;

namespace FloatDesk.App.Modules;

internal sealed class NotesModule(string database)
{
    private readonly SqliteNoteRepository _repository = new(database);

    public async Task PrepareAsync(CancellationToken cancellationToken)
    {
        await _repository.InitializeAsync(cancellationToken);
        _ = _repository.PurgeDeletedAsync(DateTimeOffset.UtcNow.AddDays(-30), cancellationToken);
    }

    public NotesWindow CreateWindow() => new(_repository);
}
