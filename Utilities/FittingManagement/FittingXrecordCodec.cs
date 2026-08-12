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
        /// <paramref name="dict"/> PHẢI đang mở ForWrite.
        /// </summary>
        public static void Write<T>(Transaction tr, DBDictionary dict, string key, T value)
        {
            if (dict == null) throw new ArgumentNullException(nameof(dict));
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("key rỗng", nameof(key));

            string json = JsonConvert.SerializeObject(value);

            if (dict.Contains(key))
            {
                var existing = (Xrecord)tr.GetObject(dict.GetAt(key), OpenMode.ForWrite);
                existing.Data = new ResultBuffer(new TypedValue((int)DxfCode.Text, json));
            }
            else
            {
                var xrec = new Xrecord { Data = new ResultBuffer(new TypedValue((int)DxfCode.Text, json)) };
                dict.SetAt(key, xrec);
                tr.AddNewlyCreatedDBObject(xrec, true);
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
        /// <paramref name="createIfMissing"/> = true thì tạo mới nếu chưa có (parent sẽ được
        /// UpgradeOpen). Trả null nếu không có và không được phép tạo.
        /// </summary>
        public static DBDictionary GetOrCreateSubDictionary(
            Transaction tr, DBDictionary parent, string name, bool createIfMissing)
        {
            if (parent == null) return null;

            if (parent.Contains(name))
                return tr.GetObject(parent.GetAt(name), OpenMode.ForRead) as DBDictionary;

            if (!createIfMissing) return null;

            var sub = new DBDictionary();
            if (!parent.IsWriteEnabled) parent.UpgradeOpen();
            parent.SetAt(name, sub);
            tr.AddNewlyCreatedDBObject(sub, true);
            Debug.WriteLine($"{LOG_PREFIX} Đã tạo sub-dictionary '{name}'.");
            return sub;
        }
    }
}
