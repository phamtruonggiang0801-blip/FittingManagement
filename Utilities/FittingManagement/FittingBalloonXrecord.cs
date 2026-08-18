using System;
using System.Collections.Generic;
using System.Diagnostics;
using Autodesk.AutoCAD.DatabaseServices;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>Metadata gắn trên MỘT đối tượng balloon, trỏ ngược về fitting mà nó chú thích.</summary>
    public class BalloonTag
    {
        /// <summary>Fitting được chú thích — khoá tra sang NOD và sang database.</summary>
        public string FittingGuid { get; set; } = "";

        /// <summary>Panel/Detail mà con số này thuộc về. Cùng fitting, khác panel ⇒ khác số.</summary>
        public string Container { get; set; } = "";

        /// <summary>"Panel" hoặc "Detail".</summary>
        public string ContainerKind { get; set; } = "";

        /// <summary>Số đã in ra trên balloon lúc gắn.</summary>
        public string Position { get; set; } = "";

        public string CreatedDate { get; set; } = "";

        public override string ToString() => $"{FittingGuid} @ {Container} = {Position}";
    }

    /// <summary>
    /// Đọc/ghi metadata trên đối tượng balloon.
    ///
    /// **Vì sao balloon phải mang metadata** (user chốt 2026-08-14N): cờ <c>FittingRecord.IsLabeled</c>
    /// chỉ nói "fitting này đã được gắn balloon", nhưng user hoàn toàn có thể XOÁ đối tượng balloon
    /// trên bản vẽ mà cờ vẫn còn. Có metadata ở cả hai đầu thì <c>Audit Project</c> mới đối chiếu được
    /// và phát hiện "đã đánh dấu nhưng balloon biến mất".
    ///
    /// Lưu trong extension dictionary của chính MLeader (cùng cơ chế Xrecord đã dùng cho fitting) —
    /// đi theo đối tượng, copy/paste sang bản vẽ khác vẫn còn, và bị xoá cùng lúc với balloon.
    /// </summary>
    public static class FittingBalloonXrecord
    {
        private const string LOG_PREFIX = "[FittingBalloonXrecord]";

        /// <summary>Khoá entry trong extension dictionary của balloon.</summary>
        private const string KEY = "MCG_BalloonTag";

        /// <summary>Gắn metadata lên một balloon vừa tạo.</summary>
        public static void Write(Transaction tr, Entity balloon, BalloonTag tag)
        {
            if (balloon == null || tag == null) return;

            try
            {
                if (balloon.ExtensionDictionary.IsNull)
                {
                    balloon.UpgradeOpen();
                    balloon.CreateExtensionDictionary();
                }

                var dict = (DBDictionary)tr.GetObject(balloon.ExtensionDictionary, OpenMode.ForWrite);
                FittingXrecordCodec.Write(tr, dict, KEY, tag);
            }
            catch (Exception ex)
            {
                // Balloon vẽ ra rồi; thiếu metadata chỉ làm Audit kém nhạy, KHÔNG được làm hỏng lệnh.
                Debug.WriteLine($"{LOG_PREFIX} Ghi metadata balloon LỖI (bỏ qua): {ex.Message}");
            }
        }

        /// <summary>Đọc metadata của một balloon. Null nếu đối tượng không phải balloon của tool.</summary>
        public static BalloonTag Read(Transaction tr, Entity balloon)
        {
            if (balloon == null || balloon.ExtensionDictionary.IsNull) return null;

            try
            {
                var dict = (DBDictionary)tr.GetObject(balloon.ExtensionDictionary, OpenMode.ForRead);
                return FittingXrecordCodec.Read<BalloonTag>(tr, dict, KEY);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Đọc metadata balloon LỖI (bỏ qua): {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Mọi balloon của tool đang có trên bản vẽ. Duyệt Model Space — balloon luôn được vẽ thẳng
        /// vào đó, không nằm lồng trong block nào.
        /// </summary>
        public static List<BalloonTag> ReadAll(Transaction tr, Database db)
        {
            var tags = new List<BalloonTag>();

            try
            {
                var ms = (BlockTableRecord)tr.GetObject(
                    SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);

                foreach (ObjectId id in ms)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent == null) continue;

                    BalloonTag tag = Read(tr, ent);
                    if (tag != null) tags.Add(tag);
                }

                Debug.WriteLine($"{LOG_PREFIX} ReadAll: {tags.Count} balloon có metadata.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} ReadAll LỖI: {ex.Message}");
            }

            return tags;
        }
    }
}
