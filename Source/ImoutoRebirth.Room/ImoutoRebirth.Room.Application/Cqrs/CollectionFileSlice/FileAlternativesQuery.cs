using ImoutoRebirth.Common.Cqrs.Abstract;

namespace ImoutoRebirth.Room.Application.Cqrs.CollectionFileSlice;

public record FileAlternativesQuery(Guid FileId) : IQuery<FileAlternatives?>;

public record FileAlternatives(string Md5, IReadOnlyCollection<string> Alternatives);
