namespace YunCai.TaxGateway.Contracts
{
    /// <summary>
    /// 电子税务局各省入口的域名表。主 API 用它校验账套里保存的报税地区是否可用，
    /// 税局服务用它拼登录页与首页，所以放在契约层，两边共用一份口径。
    /// 目前只在浙江省实机验证过直连取数，其余省份按同一套子域规则拼接。
    /// </summary>
    public static class TaxPortalRegions
    {
        private static readonly Dictionary<string, string> Subdomains = new(StringComparer.Ordinal)
        {
            ["北京市"] = "beijing",
            ["天津市"] = "tianjin",
            ["河北省"] = "hebei",
            ["山西省"] = "shanxi",
            ["内蒙古自治区"] = "neimenggu",
            ["辽宁省"] = "liaoning",
            ["吉林省"] = "jilin",
            ["黑龙江省"] = "heilongjiang",
            ["上海市"] = "shanghai",
            ["江苏省"] = "jiangsu",
            ["浙江省"] = "zhejiang",
            ["安徽省"] = "anhui",
            ["福建省"] = "fujian",
            ["江西省"] = "jiangxi",
            ["山东省"] = "shandong",
            ["河南省"] = "henan",
            ["湖北省"] = "hubei",
            ["湖南省"] = "hunan",
            ["广东省"] = "guangdong",
            ["广西壮族自治区"] = "guangxi",
            ["海南省"] = "hainan",
            ["重庆市"] = "chongqing",
            ["四川省"] = "sichuan",
            ["贵州省"] = "guizhou",
            ["云南省"] = "yunnan",
            ["西藏自治区"] = "xizang",
            ["陕西省"] = "shaanxi",
            ["甘肃省"] = "gansu",
            ["青海省"] = "qinghai",
            ["宁夏回族自治区"] = "ningxia",
            ["新疆维吾尔自治区"] = "xinjiang",
            ["新疆生产建设兵团"] = "xinjiangbt",
            ["大连市"] = "dalian",
            ["宁波市"] = "ningbo",
            ["厦门市"] = "xiamen",
            ["青岛市"] = "qingdao",
            ["深圳市"] = "shenzhen"
        };

        /// <summary>报税地区必须是省局列表里的正式名称，乱码或历史脏数据会在这里被挡下。</summary>
        public static bool IsSupportedRegion(string? region)
        {
            return Subdomains.ContainsKey((region ?? string.Empty).Trim());
        }

        /// <summary>企业电子税务局首页：按报税地区换到 etax 子域，未识别地区退回全国入口。</summary>
        public static string ResolveEtaxHomeUrl(string? region)
        {
            var name = (region ?? string.Empty).Trim();
            return Subdomains.TryGetValue(name, out var subdomain)
                ? $"https://etax.{subdomain}.chinatax.gov.cn:8443/loginb/"
                : "https://etax.chinatax.gov.cn/";
        }

        /// <summary>统一身份认证（tpass）登录页。</summary>
        public static string ResolveLoginUrl(string? region)
        {
            var name = (region ?? string.Empty).Trim();
            return Subdomains.TryGetValue(name, out var subdomain)
                ? $"https://tpass.{subdomain}.chinatax.gov.cn:8443/"
                : "https://tpass.chinatax.gov.cn:8443/";
        }

        /// <summary>
        /// 数电发票服务平台（dppt）的「全量发票查询」页：一键取票的真实取数页面。
        /// ⚠️ dppt 与企业门户 etax 是不同子域、不同登录态——发票只在 dppt 上查，
        /// 插件按账套报税地区拼到这里（浙江即 https://dppt.zhejiang.chinatax.gov.cn:8443/invoice-query/invoice-query），
        /// 未识别地区退回全国入口。
        /// </summary>
        public static string ResolveInvoiceQueryUrl(string? region)
        {
            var name = (region ?? string.Empty).Trim();
            return Subdomains.TryGetValue(name, out var subdomain)
                ? $"https://dppt.{subdomain}.chinatax.gov.cn:8443/invoice-query/invoice-query"
                : "https://dppt.chinatax.gov.cn:8443/invoice-query/invoice-query";
        }
    }
}
