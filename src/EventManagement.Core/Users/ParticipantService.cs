using EventManagement.Core.Contracts;
using EventManagement.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace EventManagement.Core.Users;

public sealed class ParticipantService(EventManagementDbContext db)
{
    public async Task<ParticipantDto> CreateAsync(CreateParticipantRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new DomainException("INVALID_PARTICIPANT", "Укажите имя участника.");
        if (request.Name.Trim().Length > 200)
            throw new DomainException("INVALID_PARTICIPANT", "Имя не длиннее 200 символов.");
        var user = new ParticipantRecord { Id = Guid.NewGuid(), Name = request.Name.Trim() };
        db.Participants.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        return new ParticipantDto(user.Id, user.Name);
    }
    public async Task<IReadOnlyList<ParticipantDto>> ListAsync(CancellationToken cancellationToken)
    {
        var items = await db.Participants.AsNoTracking().OrderBy(x => x.Name).ToListAsync(cancellationToken);
        return items.Select(x => new ParticipantDto(x.Id, x.Name)).ToArray();
    }

    public async Task<ParticipantDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await db.Participants.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new DomainException("USER_NOT_FOUND", "Участник не найден.");
        return new ParticipantDto(user.Id, user.Name);
    }
}
