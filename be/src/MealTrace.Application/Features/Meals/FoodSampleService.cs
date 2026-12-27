using MealTrace.Application.Dtos.Meals;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MealTrace.Application.Abstractions;
using MealTrace.Application.Abstractions.Repositories;
using MealTrace.Application.Features.Kitchen;
using MealTrace.Domain.Entities;
using MealTrace.Domain.Security;

namespace MealTrace.Application.Features.Meals;

public sealed partial class FoodSampleService(IFoodSampleRepository repository, IPhotoStorage storage, ICurrentActor actor, TimeProvider clock)
{
    [GeneratedRegex(@"^MT-[0-9]{6}-[A-Z0-9]{8}$")]
    private static partial Regex LabelPattern();

    private Guid Staff()
    {
        if (!actor.IsInRole(RoleNames.KitchenStaff) || actor.IsInRole(RoleNames.Admin) || actor.UserId is not Guid id)
            throw new KitchenException(403, "FORBIDDEN", "Chỉ nhân viên bếp được ghi nhận mẫu.");
        return id;
    }

    private static KitchenException Invalid() => new(400, "INVALID_SAMPLE", "Kiểm tra mã, món, giờ lấy mẫu, lượng mẫu và vị trí lưu.");
    private static KitchenException Missing() => new(404, "SAMPLE_NOT_FOUND", "Không tìm thấy mẫu hoặc ảnh.");

    public async Task<(Guid Id, bool Created)> Upload(Guid? existingId, SampleUpload input, byte[] bytes, string type, CancellationToken ct)
    {
        var user = Staff();
        var now = clock.GetUtcNow();
        var id = existingId ?? input.ClientSampleId;
        if (id == Guid.Empty || input.ClientPhotoId == Guid.Empty || input.CapturedAt == default ||
            input.CapturedAt > now.AddMinutes(5)) throw Invalid();
        var captured = input.CapturedAt.ToUniversalTime();
        var media = PhotoMediaSanitizer.SanitizeAndValidate(bytes, input.ContentType ?? type);
        if (input.Sha256 != null && !media.OriginalSha256.Equals(input.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new KitchenException(400, "CHECKSUM_MISMATCH", "Ảnh không khớp với thông tin gửi lên.");
        var sample = await repository.Find(id, ct);
        if (existingId == null)
        {
            var dish = (await repository.Dishes(input.ServingVersionId, ct)).SingleOrDefault(x => x.ServedDishId == input.ServedDishId);
            if (dish == null || input.Code is not { Length: 18 } || !LabelPattern().IsMatch(input.Code) ||
                input.Quantity is <= 0 or > 1000000 || input.Unit is not ("g" or "ml") ||
                string.IsNullOrWhiteSpace(input.Location) || input.Location.Length > 120 || input.Note?.Length > 500 ||
                input.TakenAt == default || input.TakenAt > now.AddMinutes(5)) throw Invalid();
            if (sample == null)
            {
                sample = new FoodSample
                {
                    Id = id, Code = input.Code, ServedDishId = dish.ServedDishId, DishName = dish.DishName,
                    ClassName = dish.ClassName, TakenAt = input.TakenAt.ToUniversalTime(), TakenById = user,
                    TakenBy = await repository.StaffName(user, ct), ReceivedAt = now, Quantity = input.Quantity,
                    Unit = input.Unit, Location = input.Location.Trim(), Note = input.Note?.Trim()
                };
            }
            else if (Matches(sample, input, user) && await repository.IsReplay(id, input.ClientPhotoId, user, media.OriginalSha256, captured, ct))
                return (id, false);
            else throw Conflict();
        }
        else if (sample == null) throw Missing();
        else if (await repository.IsReplay(id, input.ClientPhotoId, user, media.OriginalSha256, captured, ct)) return (id, false);
        if (sample.DisposedAt != null) throw new KitchenException(409, "SAMPLE_DISPOSED", "Mẫu đã hủy.");

        var photo = new FoodSamplePhoto
        {
            Id = input.ClientPhotoId, FoodSampleId = id, UploadedById = user, CapturedAt = captured, ReceivedAt = now,
            ContentType = media.ContentType, OriginalHash = media.OriginalSha256, ServedHash = media.ServedSha256,
            ObjectKey = $"{id:N}/{Guid.NewGuid():N}.{media.Extension}"
        };
        // A unique file per attempt prevents a racing upload from overwriting a committed image.
        await storage.WriteAtomicVerifiedAsync(photo.ObjectKey, media.ServedBytes, media.ServedSha256, ct);
        sample.Photos.Add(photo);
        if (await repository.Save(sample, existingId == null, ct)) return (id, true);

        await storage.DeleteIfExistsAsync(photo.ObjectKey, CancellationToken.None);
        var winner = await repository.Find(id, ct);
        if (winner != null && (existingId != null || Matches(winner, input, user)) &&
            await repository.IsReplay(id, input.ClientPhotoId, user, media.OriginalSha256, captured, ct))
            return (id, false);
        if (winner == null && existingId == null)
            throw new KitchenException(409, "SAMPLE_CODE_EXISTS", "Mã đã sử dụng. Tạo mã mới và thay nhãn hộp.");
        throw Conflict();
    }

    private static bool Matches(FoodSample sample, SampleUpload input, Guid user) =>
        sample.TakenById == user && sample.ServedDishId == input.ServedDishId && sample.Code == input.Code &&
        sample.Quantity == input.Quantity && sample.Unit == input.Unit && sample.Location == input.Location?.Trim() &&
        sample.Note == input.Note?.Trim() && sample.TakenAt.ToUnixTimeMilliseconds() == input.TakenAt.ToUnixTimeMilliseconds();

    private static KitchenException Conflict() => new(409, "SAMPLE_CONFLICT", "Mẫu đã thay đổi. Tải lại để kiểm tra.");

    public async Task<(byte[] Bytes, string Type)> Content(Guid id, Guid photoId, CancellationToken ct)
    {
        var image = await repository.Image(id, photoId, ct) ?? throw Missing();
        var bytes = await storage.ReadBytesAsync(image.ObjectKey, ct) ?? throw Missing();
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(image.ServedHash, StringComparison.OrdinalIgnoreCase))
            throw new KitchenException(409, "IMAGE_DAMAGED", "Tệp ảnh bị lỗi.");
        return (bytes, image.ContentType);
    }

    public async Task DisposeSample(Guid id, SampleDisposal input, CancellationToken ct)
    {
        var user = Staff();
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 500)
            throw new KitchenException(400, "INVALID_DISPOSAL", "Nhập lý do hủy mẫu (tối đa 500 ký tự).");
        var sample = await repository.Find(id, ct) ?? throw Missing();
        if (sample.DisposedAt != null) throw new KitchenException(409, "SAMPLE_DISPOSED", "Mẫu đã hủy.");
        sample.DisposedAt = clock.GetUtcNow();
        sample.DisposedBy = await repository.StaffName(user, ct);
        sample.DisposedById = user;
        sample.DisposalReason = input.Reason.Trim();
        if (!await repository.Save(sample, false, ct)) throw Conflict();
    }
}
