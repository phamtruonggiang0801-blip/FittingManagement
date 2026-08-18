using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities;
using Newtonsoft.Json;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Đọc/ghi file <c>db_&lt;project&gt;_&lt;drawing&gt;.json</c> đặt CẠNH file .dwg, và gộp nhiều
    /// file lại phục vụ tổng hợp cả dự án.
    ///
    /// Tên file do user chốt 2026-08-14C: theo BẢN VẼ chứ không theo panel — một bản vẽ chứa nhiều
    /// panel.
    /// </summary>
    public class FittingBomDatabaseService : IFittingBomDatabaseService
    {
        #region Fields
        private const string LOG_PREFIX = "[FittingBomDatabaseService]";

        /// <summary>Tiền tố tên file — cũng dùng để nhận diện file JSON của plugin khi quét thư mục.</summary>
        public const string FILE_PREFIX = "db_";
        #endregion

        #region Constructor
        /// <summary>Khởi tạo FittingBomDatabaseService</summary>
        public FittingBomDatabaseService()
        {
            Debug.WriteLine($"{LOG_PREFIX} Khởi tạo.");
        }
        #endregion

        #region Public Methods
        /// <summary>
        /// <c>&lt;thư mục dwg&gt;\db_&lt;project&gt;_&lt;drawing&gt;.json</c>.
        /// Bản vẽ chưa lưu (Name không phải đường dẫn tuyệt đối) ⇒ trả rỗng: chưa có thư mục để ghi.
        /// </summary>
        public string ResolveDatabasePath(string drawingPath, string projectName)
        {
            if (string.IsNullOrWhiteSpace(drawingPath) || !Path.IsPathRooted(drawingPath)) return "";

            string folder = Path.GetDirectoryName(drawingPath);
            if (string.IsNullOrEmpty(folder)) return "";

            string drawing = Sanitize(Path.GetFileNameWithoutExtension(drawingPath));
            string project = Sanitize(projectName);

            string name = string.IsNullOrWhiteSpace(project)
                ? $"{FILE_PREFIX}{drawing}.json"
                : $"{FILE_PREFIX}{project}_{drawing}.json";

            return Path.Combine(folder, name);
        }

        /// <summary>Đọc file; chưa có file ⇒ database RỖNG (đây là trạng thái bình thường, không phải lỗi).</summary>
        public FittingBomDatabase Load(string databasePath)
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu Load '{databasePath}'...");
            try
            {
                if (string.IsNullOrWhiteSpace(databasePath) || !File.Exists(databasePath))
                {
                    Debug.WriteLine($"{LOG_PREFIX} Chưa có file — trả về database rỗng.");
                    return new FittingBomDatabase();
                }

                string json = File.ReadAllText(databasePath);
                var db = JsonConvert.DeserializeObject<FittingBomDatabase>(json) ?? new FittingBomDatabase();

                Debug.WriteLine($"{LOG_PREFIX} Load THÀNH CÔNG — {db.Items.Count} item, {db.Containers.Count} container.");
                return db;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Load: {ex.Message}");
                throw;
            }
        }

        /// <summary>Ghi đè file JSON (định dạng thụt lề cho dễ đọc/diff khi nhiều người cùng làm).</summary>
        public void Save(string databasePath, FittingBomDatabase database)
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu Save '{databasePath}'...");
            try
            {
                if (string.IsNullOrWhiteSpace(databasePath))
                    throw new InvalidOperationException(
                        "Bản vẽ chưa được lưu nên chưa có thư mục để ghi database. Hãy SAVEAS bản vẽ rồi thử lại.");

                database.Drawing.ModifiedDate = NowIso();
                if (string.IsNullOrEmpty(database.Drawing.CreatedDate))
                    database.Drawing.CreatedDate = database.Drawing.ModifiedDate;

                string json = JsonConvert.SerializeObject(database, Formatting.Indented);
                File.WriteAllText(databasePath, json, new System.Text.UTF8Encoding(false));

                FileLogger.Log(LOG_PREFIX,
                    $"Đã ghi database: {databasePath} | {database.Items.Count} item, {database.Containers.Count} container.");
                Debug.WriteLine($"{LOG_PREFIX} Save THÀNH CÔNG.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Save: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Upsert: container đã có tên đó thì THAY nội dung (giữ <c>CreatedDate</c> gốc), chưa có thì
        /// thêm mới. Danh sách <c>Items</c> gộp theo Part ID, bản mới đè bản cũ.
        /// </summary>
        public void UpsertContainers(FittingBomDatabase database, IEnumerable<BomContainer> containers,
                                     IEnumerable<BomItemLine> items)
        {
            if (database == null) throw new ArgumentNullException(nameof(database));
            string now = NowIso();

            foreach (BomContainer incoming in containers ?? Enumerable.Empty<BomContainer>())
            {
                BomContainer existing = database.Containers.FirstOrDefault(
                    c => SameContainer(c, incoming.Kind, incoming.Name));

                if (existing == null)
                {
                    incoming.CreatedDate = now;
                    incoming.ModifiedDate = now;
                    database.Containers.Add(incoming);
                    Debug.WriteLine($"{LOG_PREFIX} Upsert TẠO MỚI '{incoming.Kind}/{incoming.Name}'.");
                    continue;
                }

                // Sửa: giữ CreatedDate gốc, thay toàn bộ nội dung bằng kết quả quét mới nhất.
                incoming.CreatedDate = existing.CreatedDate;
                incoming.ModifiedDate = now;
                database.Containers[database.Containers.IndexOf(existing)] = incoming;
                Debug.WriteLine($"{LOG_PREFIX} Upsert SỬA '{incoming.Kind}/{incoming.Name}'.");
            }

            foreach (BomItemLine item in items ?? Enumerable.Empty<BomItemLine>())
            {
                BomItemLine existing = database.Items.FirstOrDefault(
                    i => string.Equals(i.PartId ?? "", item.PartId ?? "", StringComparison.OrdinalIgnoreCase));

                if (existing == null) database.Items.Add(item);
                else database.Items[database.Items.IndexOf(existing)] = item;
            }

            database.Items = database.Items.OrderBy(i => i.OrderNo > 0 ? i.OrderNo : int.MaxValue)
                                           .ThenBy(i => i.VaultName, StringComparer.OrdinalIgnoreCase)
                                           .ToList();
        }

        /// <summary>Xoá một container khỏi database.</summary>
        public bool DeleteContainer(FittingBomDatabase database, string kind, string name)
        {
            BomContainer found = database?.Containers.FirstOrDefault(c => SameContainer(c, kind, name));
            if (found == null) return false;

            database.Containers.Remove(found);
            Debug.WriteLine($"{LOG_PREFIX} Đã xoá container '{kind}/{name}'.");
            return true;
        }

        /// <summary>
        /// Đối chiếu JSON đã lưu với NOD của bản vẽ. Ba loại lệch:
        ///   • có trong JSON, mất trên bản vẽ  → fitting đã bị xoá sau lần lưu
        ///   • có trên bản vẽ, thiếu trong JSON → thêm mới, chưa Save To DB
        ///   • order number đổi                 → đã renumber bên Fitting Manager sau lần lưu
        ///
        /// So theo **Part ID**; fitting chưa có Part ID thì lùi về **Vault Name** — cùng quy tắc
        /// fallback với bảng vẽ trên bản vẽ, nếu không mọi fitting chưa có Part ID đều bị báo lệch oan
        /// (đúng lỗi đã sửa ở `FittingSyncService`, session 2026-08-14J).
        /// </summary>
        public BomDatabaseSyncResult Reconcile(FittingBomDatabase database, IEnumerable<FittingRecord> nodRecords)
        {
            var result = new BomDatabaseSyncResult();
            if (database == null) { result.DatabaseMissing = true; return result; }

            result.ContainerCount = database.Containers.Count;

            // Chưa từng Save To DB — không có gì để đối chiếu, và đây KHÔNG phải lỗi.
            if (database.Items.Count == 0 && database.Containers.Count == 0)
            {
                result.DatabaseMissing = true;
                return result;
            }

            var inDb = database.Items
                .GroupBy(KeyOfItem, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            // NOD gom theo cùng khoá; một fitting có nhiều view block nên phải khử trùng.
            var inDrawing = (nodRecords ?? Enumerable.Empty<FittingRecord>())
                .Where(r => r != null)
                .GroupBy(KeyOfRecord, StringComparer.OrdinalIgnoreCase)
                .Where(g => !string.IsNullOrEmpty(g.Key))
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var kv in inDb)
            {
                FittingRecord rec;
                if (!inDrawing.TryGetValue(kv.Key, out rec))
                {
                    result.Drifts.Add(new BomDatabaseDrift
                    {
                        Kind = BomDriftKind.MissingInDrawing,
                        PartId = kv.Value.PartId,
                        VaultName = kv.Value.VaultName,
                        InDatabase = kv.Value.OrderNo.ToString(CultureInfo.InvariantCulture),
                        InDrawing = "(gone)"
                    });
                    continue;
                }

                int nodOrder = ParseOrder(rec.Position);
                if (nodOrder != kv.Value.OrderNo)
                {
                    result.Drifts.Add(new BomDatabaseDrift
                    {
                        Kind = BomDriftKind.OrderChanged,
                        PartId = kv.Value.PartId,
                        VaultName = kv.Value.VaultName,
                        InDatabase = kv.Value.OrderNo.ToString(CultureInfo.InvariantCulture),
                        InDrawing = rec.Position ?? ""
                    });
                }
            }

            foreach (var kv in inDrawing)
            {
                if (inDb.ContainsKey(kv.Key)) continue;

                result.Drifts.Add(new BomDatabaseDrift
                {
                    Kind = BomDriftKind.NotSavedYet,
                    PartId = kv.Value.PartCompleteId ?? "",
                    VaultName = kv.Value.FileName ?? "",
                    InDatabase = "(none)",
                    InDrawing = kv.Value.Position ?? ""
                });
            }

            FileLogger.Log(LOG_PREFIX,
                result.InSync
                    ? $"Đối chiếu JSON ↔ NOD: KHỚP ({inDb.Count} fitting, {result.ContainerCount} container)."
                    : $"Đối chiếu JSON ↔ NOD: {result.Drifts.Count} lệch — " +
                      string.Join(", ", result.Drifts.GroupBy(d => d.Kind).Select(g => $"{g.Count()} {g.Key}")));

            return result;
        }

        /// <summary>
        /// Gộp nhiều file thành fact table phẳng. Container trùng tên ở 2 file ⇒ ghi vào
        /// <c>Conflicts</c> và **tạm giữ bản MỚI HƠN**; UI phải hỏi leader rồi gọi lại nếu chọn khác.
        /// </summary>
        public BomMergeResult Merge(IEnumerable<string> databasePaths)
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu Merge...");
            var result = new BomMergeResult();

            // Khoá "kind|name" → (file, thời điểm sửa, số dòng) đã nhận, để phát hiện trùng.
            var claimed = new Dictionary<string, Tuple<string, DateTime, int>>(StringComparer.OrdinalIgnoreCase);

            foreach (string path in databasePaths ?? Enumerable.Empty<string>())
            {
                FittingBomDatabase db;
                try
                {
                    db = Load(path);
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"{Path.GetFileName(path)}: {ex.Message}");
                    continue;
                }

                result.SourceFiles.Add(path);
                var itemByPartId = db.Items.GroupBy(i => i.PartId ?? "", StringComparer.OrdinalIgnoreCase)
                                           .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                foreach (BomContainer container in db.Containers)
                {
                    string key = $"{container.Kind}|{container.Name}";
                    DateTime modified = ParseIso(container.ModifiedDate);

                    Tuple<string, DateTime, int> prev;
                    if (claimed.TryGetValue(key, out prev))
                    {
                        result.Conflicts.Add(new BomMergeConflict
                        {
                            ContainerKind = container.Kind,
                            ContainerName = container.Name,
                            FileA = prev.Item1,
                            ModifiedA = prev.Item2,
                            LinesA = prev.Item3,
                            FileB = path,
                            ModifiedB = modified,
                            LinesB = container.Lines.Count,
                            ResolvedFile = modified > prev.Item2 ? path : prev.Item1
                        });

                        // Bản cũ hơn thì bỏ qua hẳn — KHÔNG cộng dồn (sẽ nhân đôi số lượng).
                        if (modified <= prev.Item2) continue;

                        result.Rows.RemoveAll(r => string.Equals(r.ContainerKind, container.Kind, StringComparison.OrdinalIgnoreCase)
                                                && string.Equals(r.ContainerName, container.Name, StringComparison.OrdinalIgnoreCase));
                    }
                    claimed[key] = Tuple.Create(path, modified, container.Lines.Count);

                    foreach (BomContainerLine line in container.Lines)
                    {
                        BomItemLine item;
                        itemByPartId.TryGetValue(line.PartId ?? "", out item);

                        result.Rows.Add(new BomFactRow
                        {
                            ProjectName = db.Project.Name,
                            Item = db.Item.Name,
                            ContainerKind = container.Kind,
                            ContainerName = container.Name,
                            Multiplier = container.Multiplier <= 0 ? 1 : container.Multiplier,
                            VaultName = item?.VaultName ?? "",
                            PartId = line.PartId,
                            XClass = item?.XClass ?? "",
                            Description = item?.Description ?? "",
                            OrderNo = item?.OrderNo ?? 0,
                            Qty = line.Qty,
                            Pos = line.Pos,
                            SourceFile = Path.GetFileName(path)
                        });
                    }
                }
            }

            FileLogger.Log(LOG_PREFIX,
                $"Merge {result.SourceFiles.Count} file → {result.Rows.Count} dòng dữ liệu" +
                (result.Conflicts.Count > 0 ? $" | {result.Conflicts.Count} container TRÙNG TÊN" : "") +
                (result.Errors.Count > 0 ? $" | {result.Errors.Count} file lỗi" : ""));

            Debug.WriteLine($"{LOG_PREFIX} Merge THÀNH CÔNG — {result.Rows.Count} dòng.");
            return result;
        }
        #endregion

        #region Private Methods
        private static bool SameContainer(BomContainer c, string kind, string name)
            => string.Equals(c.Kind ?? "", kind ?? "", StringComparison.OrdinalIgnoreCase)
            && string.Equals(c.Name ?? "", name ?? "", StringComparison.OrdinalIgnoreCase);

        /// <summary>Khoá đối chiếu: Part ID, thiếu thì lùi về Vault Name / File Name.</summary>
        private static string KeyOfItem(BomItemLine i)
            => !string.IsNullOrWhiteSpace(i.PartId) ? i.PartId : (i.VaultName ?? "");

        private static string KeyOfRecord(FittingRecord r)
            => !string.IsNullOrWhiteSpace(r.PartCompleteId) ? r.PartCompleteId : (r.FileName ?? "");

        /// <summary>Order number từ chuỗi Position của NOD; chưa đánh số ⇒ 0.</summary>
        private static int ParseOrder(string position)
        {
            int n;
            return int.TryParse((position ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)
                ? n : 0;
        }

        private static string NowIso()
            => DateTime.Now.ToString("o", CultureInfo.InvariantCulture);

        /// <summary>Đọc lại mốc thời gian; hỏng/rỗng ⇒ <see cref="DateTime.MinValue"/> (coi như cũ nhất).</summary>
        private static DateTime ParseIso(string s)
        {
            DateTime v;
            return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out v)
                ? v : DateTime.MinValue;
        }

        private static string Sanitize(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim();
        }
        #endregion
    }
}
