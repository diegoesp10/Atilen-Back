using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Teams;
using Atilen.Application.Clubs.ManageTeams;
using Atilen.Application.Coaches;
using Atilen.Application.Coaches.Appointments;
using Atilen.Application.Coaches.Photos;
using Atilen.Application.Coaches.Profile;
using Atilen.Application.Coaches.Qualifications;

namespace Atilen.Repository.Coaches;

public interface ICoachesRepository
{
    Task<CoachDto> RedeemAppointmentAsync(RedeemAppointmentCommand command, CancellationToken cancellationToken = default);
    Task<CoachProfileDto> GetProfileAsync(Guid coachId, CancellationToken cancellationToken = default);
    Task<CoachDto> UploadPhotoAsync(CrestUpload file, CancellationToken cancellationToken = default);
    Task<CoachDto> DeletePhotoAsync(CancellationToken cancellationToken = default);
    Task<CrestFile?> OpenPhotoAsync(Guid coachId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CoachQualificationDto>> AddQualificationAsync(QualificationRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CoachQualificationDto>> UpdateQualificationAsync(Guid qualificationId, QualificationRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CoachQualificationDto>> DeleteQualificationAsync(Guid qualificationId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CoachQualificationDto>> UploadQualificationDocumentAsync(Guid qualificationId, CrestUpload file, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CoachQualificationDto>> DeleteQualificationDocumentAsync(Guid qualificationId, CancellationToken cancellationToken = default);
    Task<QualificationDocumentFile> OpenQualificationDocumentAsync(Guid coachId, Guid qualificationId, CancellationToken cancellationToken = default);
}

internal sealed class CoachesRepository(
    ICommandHandler<RedeemAppointmentCommand, CoachDto> redeem,
    IQueryHandler<GetCoachProfileQuery, CoachProfileDto> profile,
    ICommandHandler<UploadMyCoachPhotoCommand, CoachDto> uploadPhoto,
    ICommandHandler<DeleteMyCoachPhotoCommand, CoachDto> deletePhoto,
    IQueryHandler<OpenCoachPhotoQuery, CrestFile?> openPhoto,
    ICommandHandler<AddQualificationCommand, IReadOnlyList<CoachQualificationDto>> addQualification,
    ICommandHandler<UpdateQualificationCommand, IReadOnlyList<CoachQualificationDto>> updateQualification,
    ICommandHandler<DeleteQualificationCommand, IReadOnlyList<CoachQualificationDto>> deleteQualification,
    ICommandHandler<UploadQualificationDocumentCommand, IReadOnlyList<CoachQualificationDto>> uploadQualificationDocument,
    ICommandHandler<DeleteQualificationDocumentCommand, IReadOnlyList<CoachQualificationDto>> deleteQualificationDocument,
    IQueryHandler<OpenQualificationDocumentQuery, QualificationDocumentFile> openQualificationDocument) : ICoachesRepository
{
    public Task<CoachDto> RedeemAppointmentAsync(RedeemAppointmentCommand command, CancellationToken cancellationToken = default) =>
        redeem.Handle(command, cancellationToken);

    public Task<CoachProfileDto> GetProfileAsync(Guid coachId, CancellationToken cancellationToken = default) =>
        profile.Handle(new GetCoachProfileQuery(coachId), cancellationToken);

    public Task<CoachDto> UploadPhotoAsync(CrestUpload file, CancellationToken cancellationToken = default) =>
        uploadPhoto.Handle(new UploadMyCoachPhotoCommand(file), cancellationToken);

    public Task<CoachDto> DeletePhotoAsync(CancellationToken cancellationToken = default) =>
        deletePhoto.Handle(new DeleteMyCoachPhotoCommand(), cancellationToken);

    public Task<CrestFile?> OpenPhotoAsync(Guid coachId, CancellationToken cancellationToken = default) =>
        openPhoto.Handle(new OpenCoachPhotoQuery(coachId), cancellationToken);

    public Task<IReadOnlyList<CoachQualificationDto>> AddQualificationAsync(QualificationRequest request, CancellationToken cancellationToken = default) =>
        addQualification.Handle(new AddQualificationCommand(request), cancellationToken);

    public Task<IReadOnlyList<CoachQualificationDto>> UpdateQualificationAsync(Guid qualificationId, QualificationRequest request, CancellationToken cancellationToken = default) =>
        updateQualification.Handle(new UpdateQualificationCommand(qualificationId, request), cancellationToken);

    public Task<IReadOnlyList<CoachQualificationDto>> DeleteQualificationAsync(Guid qualificationId, CancellationToken cancellationToken = default) =>
        deleteQualification.Handle(new DeleteQualificationCommand(qualificationId), cancellationToken);

    public Task<IReadOnlyList<CoachQualificationDto>> UploadQualificationDocumentAsync(Guid qualificationId, CrestUpload file, CancellationToken cancellationToken = default) =>
        uploadQualificationDocument.Handle(new UploadQualificationDocumentCommand(qualificationId, file), cancellationToken);

    public Task<IReadOnlyList<CoachQualificationDto>> DeleteQualificationDocumentAsync(Guid qualificationId, CancellationToken cancellationToken = default) =>
        deleteQualificationDocument.Handle(new DeleteQualificationDocumentCommand(qualificationId), cancellationToken);

    public Task<QualificationDocumentFile> OpenQualificationDocumentAsync(Guid coachId, Guid qualificationId, CancellationToken cancellationToken = default) =>
        openQualificationDocument.Handle(new OpenQualificationDocumentQuery(coachId, qualificationId), cancellationToken);
}
