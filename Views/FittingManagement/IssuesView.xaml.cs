using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.AutoCAD.ApplicationServices;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement.Scan;
using MCG_FittingManagement.Utilities;
using MCG_FittingManagement.Utilities.FittingManagement;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>Một dòng trên grid Issues — bọc <see cref="ProjectIssue"/> thêm phần hiển thị.</summary>
    public class IssueRow
    {
        public string SeverityIcon { get; set; }
        public string SeverityText { get; set; }
        public string Title { get; set; }
        public string VaultName { get; set; }
        public bool CanLocate { get; set; }

        public ProjectIssue Source { get; set; }
    }

    /// <summary>
    /// Tab "Issues" — kết quả của **Audit Project**: mọi chỗ bản vẽ và database không khớp nhau.
    ///
    /// User chốt 2026-08-14M: *"không tự động check drawing và database, có nút Audit Project khi ấn
    /// sẽ tiến hành kiểm tra… khi click vào sẽ có thể zoom tới block hoặc đối tượng liên quan… và có
    /// icon status để người dùng biết issue đó là gì, giải quyết ra sao để người dùng có quyền kiểm
    /// soát dự án, và tool đóng vai trò hỗ trợ và cảnh báo nhanh chóng"*.
    ///
    /// Vì vậy tab này KHÔNG tự chạy khi mở bản vẽ và KHÔNG tự sửa gì — chỉ chạy khi user bấm.
    /// </summary>
    public partial class IssuesView : UserControl
    {
        private const string LOG_PREFIX = "[IssuesView]";

        private readonly IProjectAuditService _audit = new ProjectAuditService();
        private readonly IFittingLocatorService _locator = new FittingLocatorService();

        private List<ProjectIssue> _issues = new List<ProjectIssue>();

        /// <summary>Bấm zoom nhiều lần trên cùng một dòng thì duyệt qua từng chỗ fitting xuất hiện.</summary>
        private readonly Dictionary<ProjectIssue, int> _zoomIndex = new Dictionary<ProjectIssue, int>();

        public IssuesView()
        {
            InitializeComponent();
        }

        private void BtnAudit_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                ProjectAuditResult result = _audit.Audit();

                _issues = result.Issues;
                _zoomIndex.Clear();
                BindGrid();

                string dbNote = result.DatabaseMissing
                    ? "  ⚠ This drawing has never been saved to a database (Export BOM → Save To DB)."
                    : $"  Database: {Path.GetFileName(result.DatabasePath)} " +
                      $"({result.DatabaseFittingCount} fitting, {result.ContainerCount} group).";

                if (_issues.Count == 0)
                {
                    SetStatus($"No issue found — {result.DrawingFittingCount} fitting(s) on the drawing.{dbNote}");
                    return;
                }

                SetStatus($"{result.ErrorCount} error(s), {result.WarningCount} warning(s) " +
                          $"out of {_issues.Count} entr(y/ies).{dbNote}");
            }
            catch (Exception ex)
            {
                SetStatus("Audit failed.");
                MessageBox.Show(FittingErrorText.Describe(ex), "Audit Project failed",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ChkHideInfo_Changed(object sender, RoutedEventArgs e) => BindGrid();

        private void BindGrid()
        {
            bool hideInfo = ChkHideInfo.IsChecked == true;

            GridIssues.ItemsSource = _issues
                .Where(i => !hideInfo || i.Severity != IssueSeverity.Info)
                .Select(i => new IssueRow
                {
                    SeverityIcon = IconOf(i.Severity),
                    SeverityText = i.Severity.ToString(),
                    Title = i.Title,
                    VaultName = i.VaultName,
                    CanLocate = i.CanLocate,
                    Source = i
                })
                .ToList();
        }

        /// <summary>Icon trạng thái — ✖ phải sửa · ⚠ nên xem · ⓘ chỉ để biết.</summary>
        private static string IconOf(IssueSeverity severity)
        {
            switch (severity)
            {
                case IssueSeverity.Error: return "✖";
                case IssueSeverity.Warning: return "⚠";
                default: return "ⓘ";
            }
        }

        private void GridIssues_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var row = GridIssues.SelectedItem as IssueRow;
            ProjectIssue issue = row?.Source;

            TxtDetail.Text = issue?.Detail ?? "";
            TxtHowToFix.Text = issue?.HowToFix ?? "";
            TxtCode.Text = issue == null
                ? ""
                : $"{issue.Code}" +
                  (string.IsNullOrEmpty(issue.PartId) ? "" : $"  ·  Part ID {issue.PartId}") +
                  (string.IsNullOrEmpty(issue.Container) ? "" : $"  ·  {issue.Container}") +
                  (issue.CanLocate ? "" : "  ·  nothing to zoom to on this drawing");
        }

        /// <summary>
        /// Zoom tới fitting của vấn đề đang chọn. Dùng lại <see cref="IFittingLocatorService"/> —
        /// cùng cách zoom/highlight với tab Fitting Manager để trải nghiệm nhất quán.
        ///
        /// Bấm lại cùng một dòng thì nhảy sang chỗ tiếp theo: một view block thường được chèn ở
        /// nhiều nơi, chỉ zoom một chỗ thì user tưởng chỉ có một.
        /// </summary>
        private void BtnZoomToIssue_Click(object sender, RoutedEventArgs e)
        {
            var issue = (sender as FrameworkElement)?.DataContext is IssueRow row ? row.Source : null;
            if (issue == null || !issue.CanLocate) return;

            Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                int index;
                _zoomIndex.TryGetValue(issue, out index);

                FittingLocateResult result = _locator.ZoomAndHighlight(doc, issue.BlockGuids, index);
                _zoomIndex[issue] = index + 1;

                SetStatus(result.Message ?? "");
            }
            catch (Exception ex)
            {
                SetStatus("Zoom failed.");
                Debug.WriteLine($"{LOG_PREFIX} LỖI zoom: {ex.Message}");
            }
        }

        private void SetStatus(string text)
        {
            TxtStatus.Text = text;
            Debug.WriteLine($"{LOG_PREFIX} {text}");
        }
    }
}
