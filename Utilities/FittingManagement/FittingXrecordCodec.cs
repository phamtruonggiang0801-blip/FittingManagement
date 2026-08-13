using System;
using System.Diagnostics;
using Autodesk.AutoCAD.DatabaseServices;
using Newtonsoft.Json;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Tầng thấp nhất: đọc/ghi 1 object dạng JSON vào Xrecord bên trong 1 DBDictionary.
    ///
    /// Dùng chung cho CẢ HAI nơi lưu (2 nơi khác vị trí nhưng cùng payload):
    ///   - NOD "MCG_FITTING_CATALOG"                → FittingCatalogStore
    ///   - ExtensionDictionary của BlockTableRecord  → FittingBlockXrecord
    ///
    /// Dùng Xrecord chứ KHÔNG dùng XData: XData giới hạn 255 ký tự/chuỗi, không đủ cho
    /// ExtraProperties động + Accessories. Tiền lệ đã có trong repo — xem SaveRowSnapshot /
    /// TryReadRowSnapshot tại Services/FittingManagement/Library/FittingManagementService.FittingTable.cs.
    /// </summary>
    internal static class FittingXrecordCodec
    {
        private const string LOG_PREFIX = "[FittingXrecordCodec]";

        /// <summary>
        /// Upsert <paramref name="value"/> (serialize JSON) vào <paramref name="key"/>.
        /// Tự UpgradeOpen <paramref name="dict"/> nếu caller lỡ truyền vào bản mở ForRead —
        /// ghi lên dictionary ForRead làm AutoCAD ném eNotOpenForWrite và ABORT cả phiên,
        /// không phải exception bắt được, nên phải chặn ngay tại đây.
        /// </summary>
        public static void Write<T>(Transaction tr, DBDictionary dict, string key, T value)
            => Write(tr, dict, key, value, ObjectId.Null);

        /// <summary>
        /// Như <see cref="Write{T}(Transaction, DBDictionary, string, T)"/>, kèm gắn HARD POINTER
        /// tới <paramref name="hardRef"/> để CHỐNG PURGE cho đối tượng đó.
        ///
        /// Cơ chế: `PURGE` chỉ xoá đối tượng KHÔNG còn ai tham chiếu. Một hard pointer (DXF 340)
        /// nằm trong Xrecord chính là một tham chiếu, nên block được trỏ tới trở thành
        /// "không purge được" — đúng thứ ta cần: fitting đã vào catalog thì xoá hình được nhưng
        /// KHÔNG được purge mất định nghĩa (mất định nghĩa là mất hình, Insert không vẽ lại được).
        ///
        /// Dùng 340 (hard pointer) chứ KHÔNG dùng 330 (soft pointer): soft pointer không ngăn purge.
        /// Lưu bằng mã pointer chứ không lưu handle dạng chuỗi vì AutoCAD tự dịch pointer sang
        /// handle khi ghi file và giải ngược khi mở — ObjectId thô không sống qua phiên làm việc.
        ///
        /// Gỡ bảo vệ = xoá entry Xrecord (xem <c>FittingCatalogStore.Remove</c>): hết tham chiếu
        /// thì block purge được trở lại. Nhờ vậy "nằm trong catalog" ⇔ "được bảo vệ".
        /// </summary>
        public static void Write<T>(Transaction tr, DBDictionary dict, string key, T value, ObjectId hardRef)
        {
            if (dict == null) throw new ArgumentNullException(nameof(dict));
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("key rỗng", nameof(key));

            if (!dict.IsWriteEnabled) dict.UpgradeOpen();

            string json = JsonConvert.SerializeObject(value);

            // JSON LUÔN nằm ở phần tử [0] — Read chỉ đọc phần tử đầu, nên thêm pointer ở sau
            // không phá được dữ liệu do bản cũ ghi (và ngược lại).
            var buffer = new ResultBuffer(new TypedValue((int)DxfCode.Text, json));
            if (!hardRef.IsNull)
                buffer.Add(new TypedValue((int)DxfCode.HardPointerId, hardRef));

            if (dict.Contains(key))
            {
                var existing = (Xrecord)tr.GetObject(dict.GetAt(key), OpenMode.ForWrite);
                existing.Data = buffer;
            }
            else
            {
                var xrec = new Xrecord { Data = buffer };
                dict.SetAt(key, xrec);
                tr.AddNewlyCreatedDBObject(xrec, true);
            }
        }

        /// <summary>
        /// Entry tại <paramref name="key"/> đã có hard pointer chống purge chưa.
        /// Dùng để bước tự vá lúc Scan biết entry nào cần ghi lại, tránh ghi đè vô ích cả catalog.
        /// </summary>
        public static bool HasHardReference(Transaction tr, DBDictionary dict, string key)
        {
            if (dict == null || string.IsNullOrEmpty(key) || !dict.Contains(key)) return false;

            try
            {
                if (!(tr.GetObject(dict.GetAt(key), OpenMode.ForRead) is Xrecord xrec)) return false;

                TypedValue[] data = xrec.Data?.AsArray();
                if (data == null) return false;

                foreach (TypedValue tv in data)
                {
                    if (tv.TypeCode != (short)DxfCode.HardPointerId) continue;
                    if (tv.Value is ObjectId id && !id.IsNull && !id.IsErased) return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI HasHardReference(key={key}): {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Đọc object tại <paramref name="key"/>. Trả null nếu dict null / thiếu key / JSON hỏng —
        /// KHÔNG throw, vì dữ liệu nằm trong file .dwg do user quản lý, luôn có khả năng bị hỏng
        /// hoặc do bản cũ ghi. Caller tự quyết định fallback.
        /// </summary>
        public static T Read<T>(Transaction tr, DBDictionary dict, string key) where T : class
        {
            if (dict == null || string.IsNullOrEmpty(key) || !dict.Contains(key)) return null;
            try
            {
                if (!(tr.GetObject(dict.GetAt(key), OpenMode.ForRead) is Xrecord xrec)) return null;

                TypedValue[] data = xrec.Data?.AsArray();
                if (data == null || data.Length == 0) return null;

                string json = data[0].Value as string;
                if (string.IsNullOrEmpty(json)) return null;

                return JsonConvert.DeserializeObject<T>(json);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Read(key={key}): {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Lấy sub-dictionary <paramref name="name"/> nằm trong <paramref name="parent"/>.
        ///
        /// <paramref name="forWrite"/> = ý định của caller:
        ///   true  → mở ForWrite, tạo mới nếu chưa có (parent được UpgradeOpen)
        ///   false → mở ForRead, trả null nếu chưa có
        ///
        /// Chỗ này từng chỉ mở ForRead cho dictionary ĐÃ TỒN TẠI kể cả khi caller định ghi.
        /// Lần ghi ĐẦU TIÊN thì không lộ (dictionary vừa `new` nên đang write-enabled), nhưng
        /// mọi lần ghi SAU vào bản vẽ đã có catalog đều làm AutoCAD ABORT với eNotOpenForWrite.
        /// </summary>
        public static DBDictionary GetOrCreateSubDictionary(
            Transaction tr, DBDictionary parent, string name, bool forWrite)
        {
            if (parent == null) return null;

            if (parent.Contains(name))
            {
                return tr.GetObject(parent.GetAt(name),
                    forWrite ? OpenMode.ForWrite : OpenMode.ForRead) as DBDictionary;
            }

            if (!forWrite) return null;

            var sub = new DBDictionary();
            if (!parent.IsWriteEnabled) parent.UpgradeOpen();
            parent.SetAt(name, sub);
            tr.AddNewlyCreatedDBObject(sub, true);
            Debug.WriteLine($"{LOG_PREFIX} Đã tạo sub-dictionary '{name}'.");
            return sub;
        }
    }
}
