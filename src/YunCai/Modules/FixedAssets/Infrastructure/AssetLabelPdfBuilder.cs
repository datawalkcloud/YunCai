using System.Text;
using PaperSharp;
using QRCoder;
using YunCai.Modules.FixedAssets.Application;

namespace YunCai.Modules.FixedAssets.Infrastructure
{
    /// <summary>
    /// 资产标签 PDF 生成器：每张标签含资产编号 / 名称 / 类别 / 部门 / 存放地点 / 责任人 与定位二维码，
    /// 版式为 A4 网格（每行 2 张），标签间距留裁切缝。二维码内容为资产编号
    /// （配置扫码地址前缀时为「{baseUrl}?code=编号」，供移动端定位卡片）。
    /// </summary>
    public static class AssetLabelPdfBuilder
    {
        public static byte[] Build(IReadOnlyList<FixedAssetDto> assets, string accountSetName, string? scanBaseUrl)
        {
            var css = new StringBuilder()
                .Append("@page { size: 210mm 297mm; margin: 8mm; }")
                .Append("body { margin: 0; color: #000; font-size: 8.5pt; font-family: \"Noto Sans SC\", \"Microsoft YaHei\", sans-serif; }")
                .Append("table.labels { border-collapse: separate; border-spacing: 3mm; table-layout: fixed; width: 100%; }")
                .Append("td.label { border: 0.5pt dashed #999; width: 50%; vertical-align: top; padding: 2.5mm; }")
                .Append(".brand { font-weight: bold; font-size: 9pt; margin-bottom: 1mm; }")
                .Append(".row { display: block; }")
                .Append(".code { font-weight: bold; font-size: 10pt; }")
                .Append("table.grid { border-collapse: collapse; width: 100%; }")
                .Append("table.grid td { border: 0; padding: 0; }")
                .ToString();

            var html = new StringBuilder("<html><head><title>资产标签</title></head><body><table class='labels'><tr>");
            var cell = 0;
            foreach (var asset in assets)
            {
                html.Append("<td class='label'>");
                html.Append("<div class='brand'>").Append(Esc(accountSetName)).Append("</div>");
                html.Append("<div class='code'>").Append(Esc(asset.Code)).Append("</div>");
                Field(html, "名称", asset.Name);
                Field(html, "类别", asset.CategoryName);
                Field(html, "部门", asset.Dept);
                Field(html, "存放地点", asset.Location);
                Field(html, "责任人", asset.Manager);
                Field(html, "使用人", asset.Occupant);
                html.Append(QrImage(asset.Code, scanBaseUrl));
                html.Append("</td>");
                cell++;
                if (cell % 2 == 0)
                {
                    html.Append("</tr><tr>");
                }
            }

            if (cell % 2 != 0)
            {
                html.Append("<td></td>");
            }

            html.Append("</tr></table></body></html>");
            return Renderer.RenderPdf(html.ToString(), css.ToString(), PageSize.A4);
        }

        private static void Field(StringBuilder html, string label, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                html.Append("<div class='row'>").Append(Esc(label)).Append("：").Append(Esc(value)).Append("</div>");
            }
        }

        /// <summary>二维码图片：PNG data URL（QRCoder PngByte，不依赖 System.Drawing，跨平台可渲染）。</summary>
        private static string QrImage(string code, string? scanBaseUrl)
        {
            var payload = string.IsNullOrWhiteSpace(scanBaseUrl) ? code : $"{scanBaseUrl.TrimEnd('?').TrimEnd()}?code={Uri.EscapeDataString(code)}";
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
            var png = new PngByteQRCode(data).GetGraphic(8);
            return $"<img src='data:image/png;base64,{Convert.ToBase64String(png)}' style='width:24mm;height:24mm;margin-top:1.5mm;'/>";
        }

        private static string Esc(string? value)
            => (value ?? string.Empty)
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("'", "&#39;");
    }
}
