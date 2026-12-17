using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddCurrentEnterprisePresetChart : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "preset_accounts",
                columns: new[] { "id", "category", "code", "direction", "name", "order_no", "parent_code", "standard" },
                values: new object[,]
                {
                    { 825, 1, "1001", 1, "库存现金", 1, null, 5 },
                    { 826, 1, "1002", 1, "银行存款", 2, null, 5 },
                    { 827, 1, "1012", 1, "其他货币资金", 3, null, 5 },
                    { 828, 1, "101201", 1, "外埠存款", 4, "1012", 5 },
                    { 829, 1, "101202", 1, "银行本票存款", 5, "1012", 5 },
                    { 830, 1, "101203", 1, "银行汇票存款", 6, "1012", 5 },
                    { 831, 1, "101204", 1, "信用卡存款", 7, "1012", 5 },
                    { 832, 1, "101205", 1, "信用证保证金存款", 8, "1012", 5 },
                    { 833, 1, "101206", 1, "存出投资款", 9, "1012", 5 },
                    { 834, 1, "1101", 1, "交易性金融资产", 10, null, 5 },
                    { 835, 1, "110101", 1, "本金", 11, "1101", 5 },
                    { 836, 1, "11010101", 1, "股票", 12, "110101", 5 },
                    { 837, 1, "11010102", 1, "债券", 13, "110101", 5 },
                    { 838, 1, "11010103", 1, "基金", 14, "110101", 5 },
                    { 839, 1, "11010104", 1, "权证", 15, "110101", 5 },
                    { 840, 1, "11010199", 1, "其他", 16, "110101", 5 },
                    { 841, 1, "110102", 1, "公允价值变动", 17, "1101", 5 },
                    { 842, 1, "11010201", 1, "股票", 18, "110102", 5 },
                    { 843, 1, "11010202", 1, "债券", 19, "110102", 5 },
                    { 844, 1, "11010203", 1, "基金", 20, "110102", 5 },
                    { 845, 1, "11010204", 1, "权证", 21, "110102", 5 },
                    { 846, 1, "11010299", 1, "其他", 22, "110102", 5 },
                    { 847, 1, "1102", 1, "衍生金融资产", 23, null, 5 },
                    { 848, 1, "1121", 1, "应收票据", 24, null, 5 },
                    { 849, 1, "1122", 1, "应收账款", 25, null, 5 },
                    { 850, 1, "1123", 1, "预付账款", 26, null, 5 },
                    { 851, 1, "1124", 1, "应收款项融资", 27, null, 5 },
                    { 852, 1, "1125", 1, "合同资产", 28, null, 5 },
                    { 853, 1, "1126", 2, "合同资产减值准备", 29, null, 5 },
                    { 854, 1, "1131", 1, "应收股利", 30, null, 5 },
                    { 855, 1, "1132", 1, "应收利息", 31, null, 5 },
                    { 856, 1, "1221", 1, "其他应收款", 32, null, 5 },
                    { 857, 1, "1231", 2, "坏账准备", 33, null, 5 },
                    { 858, 1, "123101", 2, "应收账款坏账准备", 34, "1231", 5 },
                    { 859, 1, "123102", 2, "其他应收款坏账准备", 35, "1231", 5 },
                    { 860, 1, "1321", 1, "受托代销商品", 36, null, 5 },
                    { 861, 1, "1401", 1, "材料采购", 37, null, 5 },
                    { 862, 1, "1402", 1, "在途物资", 38, null, 5 },
                    { 863, 1, "1403", 1, "原材料", 39, null, 5 },
                    { 864, 1, "1404", 1, "材料成本差异", 40, null, 5 },
                    { 865, 1, "1405", 1, "库存商品", 41, null, 5 },
                    { 866, 1, "1406", 1, "发出商品", 42, null, 5 },
                    { 867, 1, "1407", 2, "商品进销差价", 43, null, 5 },
                    { 868, 1, "1408", 1, "委托加工物资", 44, null, 5 },
                    { 869, 1, "1411", 1, "周转材料", 45, null, 5 },
                    { 870, 1, "1471", 2, "存货跌价准备", 46, null, 5 },
                    { 871, 1, "1472", 1, "合同履约成本", 47, null, 5 },
                    { 872, 1, "1473", 2, "合同履约成本减值准备", 48, null, 5 },
                    { 873, 1, "1474", 1, "合同取得成本", 49, null, 5 },
                    { 874, 1, "1475", 2, "合同取得成本减值准备", 50, null, 5 },
                    { 875, 1, "1476", 1, "应收退货成本", 51, null, 5 },
                    { 876, 1, "1481", 1, "持有待售资产", 52, null, 5 },
                    { 877, 1, "1482", 2, "持有待售资产减值准备", 53, null, 5 },
                    { 878, 1, "1501", 1, "债权投资", 54, null, 5 },
                    { 879, 1, "150101", 1, "投资成本", 55, "1501", 5 },
                    { 880, 1, "150102", 1, "利息调整", 56, "1501", 5 },
                    { 881, 1, "150103", 1, "应计利息", 57, "1501", 5 },
                    { 882, 1, "1502", 2, "债权投资减值准备", 58, null, 5 },
                    { 883, 1, "1503", 1, "其他债权投资", 59, null, 5 },
                    { 884, 1, "150301", 1, "投资成本", 60, "1503", 5 },
                    { 885, 1, "150302", 1, "利息调整", 61, "1503", 5 },
                    { 886, 1, "150303", 1, "应计利息", 62, "1503", 5 },
                    { 887, 1, "150304", 1, "公允价值变动", 63, "1503", 5 },
                    { 888, 1, "1504", 1, "其他权益工具投资", 64, null, 5 },
                    { 889, 1, "1505", 1, "其他非流动金融资产", 65, null, 5 },
                    { 890, 1, "1511", 1, "长期股权投资", 66, null, 5 },
                    { 891, 1, "151101", 1, "投资成本", 67, "1511", 5 },
                    { 892, 1, "151102", 1, "损益调整", 68, "1511", 5 },
                    { 893, 1, "151103", 1, "所有者权益其他变动", 69, "1511", 5 },
                    { 894, 1, "1512", 2, "长期股权投资减值准备", 70, null, 5 },
                    { 895, 1, "1521", 1, "投资性房地产", 71, null, 5 },
                    { 896, 1, "152101", 1, "成本", 72, "1521", 5 },
                    { 897, 1, "152102", 1, "公允价值变动", 73, "1521", 5 },
                    { 898, 1, "1531", 1, "长期应收款", 74, null, 5 },
                    { 899, 1, "1532", 1, "未实现融资收益", 75, null, 5 },
                    { 900, 1, "1601", 1, "固定资产", 76, null, 5 },
                    { 901, 1, "1602", 2, "累计折旧", 77, null, 5 },
                    { 902, 1, "1603", 2, "固定资产减值准备", 78, null, 5 },
                    { 903, 1, "1604", 1, "在建工程", 79, null, 5 },
                    { 904, 1, "160401", 1, "建筑工程", 80, "1604", 5 },
                    { 905, 1, "160402", 1, "安装工程", 81, "1604", 5 },
                    { 906, 1, "160403", 1, "在安装设备", 82, "1604", 5 },
                    { 907, 1, "160404", 1, "待摊支出", 83, "1604", 5 },
                    { 908, 1, "1605", 1, "工程物资", 84, null, 5 },
                    { 909, 1, "160501", 1, "专用材料", 85, "1605", 5 },
                    { 910, 1, "160502", 1, "专用设备", 86, "1605", 5 },
                    { 911, 1, "160503", 1, "预付大型设备款", 87, "1605", 5 },
                    { 912, 1, "160504", 1, "为生产准备的工具及器具", 88, "1605", 5 },
                    { 913, 1, "1606", 1, "固定资产清理", 89, null, 5 },
                    { 914, 1, "1607", 1, "使用权资产", 90, null, 5 },
                    { 915, 1, "1608", 2, "使用权资产累计折旧", 91, null, 5 },
                    { 916, 1, "1609", 2, "使用权资产减值准备", 92, null, 5 },
                    { 917, 1, "1621", 1, "生产性生物资产", 93, null, 5 },
                    { 918, 1, "1622", 2, "生产性生物资产累计折旧", 94, null, 5 },
                    { 919, 1, "1701", 1, "无形资产", 95, null, 5 },
                    { 920, 1, "1702", 2, "累计摊销", 96, null, 5 },
                    { 921, 1, "1703", 2, "无形资产减值准备", 97, null, 5 },
                    { 922, 1, "1711", 1, "商誉", 98, null, 5 },
                    { 923, 1, "1801", 1, "长期待摊费用", 99, null, 5 },
                    { 924, 1, "1811", 1, "递延所得税资产", 100, null, 5 },
                    { 925, 1, "1901", 1, "待处理财产损溢", 101, null, 5 },
                    { 926, 2, "2001", 2, "短期借款", 102, null, 5 },
                    { 927, 2, "2101", 2, "交易性金融负债", 103, null, 5 },
                    { 928, 2, "2102", 2, "衍生金融负债", 104, null, 5 },
                    { 929, 2, "210101", 2, "本金", 105, "2101", 5 },
                    { 930, 2, "210102", 2, "公允价值变动", 106, "2101", 5 },
                    { 931, 2, "2201", 2, "应付票据", 107, null, 5 },
                    { 932, 2, "2202", 2, "应付账款", 108, null, 5 },
                    { 933, 2, "2203", 2, "预收账款", 109, null, 5 },
                    { 934, 2, "2204", 2, "合同负债", 110, null, 5 },
                    { 935, 2, "2211", 2, "应付职工薪酬", 111, null, 5 },
                    { 936, 2, "221101", 2, "工资", 112, "2211", 5 },
                    { 937, 2, "221102", 2, "职工福利", 113, "2211", 5 },
                    { 938, 2, "221103", 2, "社会保险费", 114, "2211", 5 },
                    { 939, 2, "221104", 2, "住房公积金", 115, "2211", 5 },
                    { 940, 2, "221105", 2, "工会经费", 116, "2211", 5 },
                    { 941, 2, "221106", 2, "职工教育经费", 117, "2211", 5 },
                    { 942, 2, "221107", 2, "解除职工劳动关系补偿", 118, "2211", 5 },
                    { 943, 2, "221108", 2, "奖金", 119, "2211", 5 },
                    { 944, 2, "2221", 2, "应交税费", 120, null, 5 },
                    { 945, 2, "222101", 2, "应交增值税", 121, "2221", 5 },
                    { 946, 2, "22210101", 1, "进项税额", 122, "222101", 5 },
                    { 947, 2, "22210102", 1, "销项税额抵减", 123, "222101", 5 },
                    { 948, 2, "22210103", 1, "已交税金", 124, "222101", 5 },
                    { 949, 2, "22210104", 1, "转出未交增值税", 125, "222101", 5 },
                    { 950, 2, "22210105", 1, "减免税款", 126, "222101", 5 },
                    { 951, 2, "22210106", 1, "出口抵减内销产品应纳税额", 127, "222101", 5 },
                    { 952, 2, "22210107", 2, "销项税额", 128, "222101", 5 },
                    { 953, 2, "22210108", 2, "出口退税", 129, "222101", 5 },
                    { 954, 2, "22210109", 2, "进项税额转出", 130, "222101", 5 },
                    { 955, 2, "22210110", 2, "转出多交增值税", 131, "222101", 5 },
                    { 956, 2, "222102", 2, "未交增值税", 132, "2221", 5 },
                    { 957, 2, "222103", 1, "预交增值税", 133, "2221", 5 },
                    { 958, 2, "222104", 1, "待抵扣进项税额", 134, "2221", 5 },
                    { 959, 2, "222105", 1, "待认证进项税额", 135, "2221", 5 },
                    { 960, 2, "222106", 2, "待转销项税额", 136, "2221", 5 },
                    { 961, 2, "222107", 1, "增值税留抵税额", 137, "2221", 5 },
                    { 962, 2, "222108", 2, "简易计税", 138, "2221", 5 },
                    { 963, 2, "222109", 2, "转让金融商品应交增值税", 139, "2221", 5 },
                    { 964, 2, "222110", 2, "代扣代交增值税", 140, "2221", 5 },
                    { 965, 2, "222111", 2, "应交所得税", 141, "2221", 5 },
                    { 966, 2, "222112", 2, "应交个人所得税", 142, "2221", 5 },
                    { 967, 2, "222113", 2, "应交教育费附加", 143, "2221", 5 },
                    { 968, 2, "222114", 2, "应交城市维护建设税", 144, "2221", 5 },
                    { 969, 2, "222115", 2, "应交地方教育费附加", 145, "2221", 5 },
                    { 970, 2, "222116", 2, "应交土地增值税", 146, "2221", 5 },
                    { 971, 2, "222117", 2, "应交资源税", 147, "2221", 5 },
                    { 972, 2, "222118", 2, "应交房产税", 148, "2221", 5 },
                    { 973, 2, "222119", 2, "应交土地使用税", 149, "2221", 5 },
                    { 974, 2, "222120", 2, "应交车船使用税", 150, "2221", 5 },
                    { 975, 2, "222121", 2, "应交消费税", 151, "2221", 5 },
                    { 976, 2, "222122", 2, "应交矿产资源补偿费", 152, "2221", 5 },
                    { 977, 2, "222123", 2, "应交印花税", 153, "2221", 5 },
                    { 978, 2, "222124", 2, "应交关税", 154, "2221", 5 },
                    { 979, 2, "2231", 2, "应付股利", 155, null, 5 },
                    { 980, 2, "2232", 2, "应付利息", 156, null, 5 },
                    { 981, 2, "2241", 2, "其他应付款", 157, null, 5 },
                    { 982, 2, "2245", 2, "持有待售负债", 158, null, 5 },
                    { 983, 2, "2314", 2, "受托代销商品款", 159, null, 5 },
                    { 984, 2, "2401", 2, "递延收益", 160, null, 5 },
                    { 985, 2, "2501", 2, "长期借款", 161, null, 5 },
                    { 986, 2, "250101", 2, "本金", 162, "2501", 5 },
                    { 987, 2, "250102", 2, "利息调整", 163, "2501", 5 },
                    { 988, 2, "2502", 2, "应付债券", 164, null, 5 },
                    { 989, 2, "250201", 2, "债券面值", 165, "2502", 5 },
                    { 990, 2, "250202", 2, "利息调整", 166, "2502", 5 },
                    { 991, 2, "250203", 2, "应计利息", 167, "2502", 5 },
                    { 992, 2, "2701", 2, "长期应付款", 168, null, 5 },
                    { 993, 2, "2702", 2, "未确认融资费用", 169, null, 5 },
                    { 994, 2, "2703", 2, "租赁负债", 170, null, 5 },
                    { 995, 2, "2711", 2, "专项应付款", 171, null, 5 },
                    { 996, 2, "2801", 2, "预计负债", 172, null, 5 },
                    { 997, 2, "2901", 2, "递延所得税负债", 173, null, 5 },
                    { 998, 1, "3101", 1, "衍生工具", 174, null, 5 },
                    { 999, 1, "3201", 1, "套期工具", 175, null, 5 },
                    { 1000, 1, "3202", 1, "被套期项目", 176, null, 5 },
                    { 1001, 3, "4001", 2, "实收资本", 177, null, 5 },
                    { 1002, 3, "4002", 2, "资本公积", 178, null, 5 },
                    { 1003, 3, "400201", 2, "资本溢价", 179, "4002", 5 },
                    { 1004, 3, "400202", 2, "股本溢价", 180, "4002", 5 },
                    { 1005, 3, "400203", 2, "其他资本公积", 181, "4002", 5 },
                    { 1006, 3, "4003", 2, "其他综合收益", 182, null, 5 },
                    { 1007, 3, "4004", 2, "其他权益工具", 183, null, 5 },
                    { 1008, 3, "4005", 2, "专项储备", 184, null, 5 },
                    { 1009, 3, "4101", 2, "盈余公积", 185, null, 5 },
                    { 1010, 3, "410101", 2, "法定盈余公积", 186, "4101", 5 },
                    { 1011, 3, "410102", 2, "任意盈余公积", 187, "4101", 5 },
                    { 1012, 3, "410103", 2, "法定公益金", 188, "4101", 5 },
                    { 1013, 3, "410104", 2, "储备基金", 189, "4101", 5 },
                    { 1014, 3, "410105", 2, "企业发展基金", 190, "4101", 5 },
                    { 1015, 3, "410106", 2, "利润归还投资", 191, "4101", 5 },
                    { 1016, 3, "4103", 2, "本年利润", 192, null, 5 },
                    { 1017, 3, "4104", 2, "利润分配", 193, null, 5 },
                    { 1018, 3, "410401", 1, "提取法定盈余公积", 194, "4104", 5 },
                    { 1019, 3, "410402", 1, "提取任意盈余公积", 195, "4104", 5 },
                    { 1020, 3, "410403", 1, "提取法定公益金", 196, "4104", 5 },
                    { 1021, 3, "410404", 1, "应付现金股利或利润", 197, "4104", 5 },
                    { 1022, 3, "410405", 1, "转作股本的利润", 198, "4104", 5 },
                    { 1023, 3, "410406", 1, "盈余公积补亏", 199, "4104", 5 },
                    { 1024, 3, "410407", 1, "提取储备基金", 200, "4104", 5 },
                    { 1025, 3, "410408", 1, "提取企业发展基金", 201, "4104", 5 },
                    { 1026, 3, "410409", 1, "提取职工奖励及福利基金", 202, "4104", 5 },
                    { 1027, 3, "410410", 1, "利润归还投资", 203, "4104", 5 },
                    { 1028, 3, "410411", 2, "未分配利润", 204, "4104", 5 },
                    { 1029, 3, "4201", 1, "库存股", 205, null, 5 },
                    { 1030, 4, "5001", 1, "生产成本", 206, null, 5 },
                    { 1031, 4, "500101", 1, "基本生产成本", 207, "5001", 5 },
                    { 1032, 4, "500102", 1, "辅助生产成本", 208, "5001", 5 },
                    { 1033, 4, "5101", 1, "制造费用", 209, null, 5 },
                    { 1034, 4, "5201", 1, "劳务成本", 210, null, 5 },
                    { 1035, 4, "5301", 1, "研发支出", 211, null, 5 },
                    { 1036, 4, "530101", 1, "费用化支出", 212, "5301", 5 },
                    { 1037, 4, "530102", 1, "资本化支出", 213, "5301", 5 },
                    { 1038, 5, "6001", 2, "主营业务收入", 214, null, 5 },
                    { 1039, 5, "6051", 2, "其他业务收入", 215, null, 5 },
                    { 1040, 5, "6101", 2, "公允价值变动损益", 216, null, 5 },
                    { 1041, 5, "6111", 2, "投资收益", 217, null, 5 },
                    { 1042, 5, "6115", 2, "资产处置损益", 218, null, 5 },
                    { 1043, 5, "6116", 2, "净敞口套期损益", 219, null, 5 },
                    { 1044, 5, "6117", 2, "其他收益", 220, null, 5 },
                    { 1045, 5, "6301", 2, "营业外收入", 221, null, 5 },
                    { 1046, 5, "6401", 1, "主营业务成本", 222, null, 5 },
                    { 1047, 5, "6402", 1, "其他业务成本", 223, null, 5 },
                    { 1048, 5, "6403", 1, "税金及附加", 224, null, 5 },
                    { 1049, 5, "6601", 1, "销售费用", 225, null, 5 },
                    { 1050, 5, "660101", 1, "办公费", 226, "6601", 5 },
                    { 1051, 5, "660102", 1, "房租", 227, "6601", 5 },
                    { 1052, 5, "660103", 1, "物业管理费", 228, "6601", 5 },
                    { 1053, 5, "660104", 1, "水电费", 229, "6601", 5 },
                    { 1054, 5, "660105", 1, "交际应酬费", 230, "6601", 5 },
                    { 1055, 5, "660106", 1, "市内交通费", 231, "6601", 5 },
                    { 1056, 5, "660107", 1, "差旅费", 232, "6601", 5 },
                    { 1057, 5, "660108", 1, "补助", 233, "6601", 5 },
                    { 1058, 5, "660109", 1, "通讯费", 234, "6601", 5 },
                    { 1059, 5, "660110", 1, "工资", 235, "6601", 5 },
                    { 1060, 5, "660111", 1, "佣金", 236, "6601", 5 },
                    { 1061, 5, "660112", 1, "保险金", 237, "6601", 5 },
                    { 1062, 5, "660113", 1, "福利费", 238, "6601", 5 },
                    { 1063, 5, "660114", 1, "包装费", 239, "6601", 5 },
                    { 1064, 5, "660115", 1, "广告和业务宣传费", 240, "6601", 5 },
                    { 1065, 5, "660116", 1, "商品维修费", 241, "6601", 5 },
                    { 1066, 5, "660117", 1, "预计产品质量保证损失", 242, "6601", 5 },
                    { 1067, 5, "660118", 1, "运输费", 243, "6601", 5 },
                    { 1068, 5, "660119", 1, "装卸费", 244, "6601", 5 },
                    { 1069, 5, "660120", 1, "折旧费", 245, "6601", 5 },
                    { 1070, 5, "660121", 1, "计提福利", 246, "6601", 5 },
                    { 1071, 5, "660122", 1, "职工教育经费", 247, "6601", 5 },
                    { 1072, 5, "660123", 1, "业务招待费", 248, "6601", 5 },
                    { 1073, 5, "660124", 1, "劳务费", 249, "6601", 5 },
                    { 1074, 5, "660199", 1, "其他", 250, "6601", 5 },
                    { 1075, 5, "6602", 1, "管理费用", 251, null, 5 },
                    { 1076, 5, "660201", 1, "办公费", 252, "6602", 5 },
                    { 1077, 5, "660202", 1, "房租", 253, "6602", 5 },
                    { 1078, 5, "660203", 1, "物业管理费", 254, "6602", 5 },
                    { 1079, 5, "660204", 1, "水电费", 255, "6602", 5 },
                    { 1080, 5, "660205", 1, "交际应酬费", 256, "6602", 5 },
                    { 1081, 5, "660206", 1, "市内交通费", 257, "6602", 5 },
                    { 1082, 5, "660207", 1, "差旅费", 258, "6602", 5 },
                    { 1083, 5, "660208", 1, "通讯费", 259, "6602", 5 },
                    { 1084, 5, "660209", 1, "工资", 260, "6602", 5 },
                    { 1085, 5, "660210", 1, "保险金", 261, "6602", 5 },
                    { 1086, 5, "660211", 1, "福利费", 262, "6602", 5 },
                    { 1087, 5, "660212", 1, "工会经费", 263, "6602", 5 },
                    { 1088, 5, "660213", 1, "董事会费", 264, "6602", 5 },
                    { 1089, 5, "660214", 1, "聘请中介机构费", 265, "6602", 5 },
                    { 1090, 5, "660215", 1, "咨询费", 266, "6602", 5 },
                    { 1091, 5, "660216", 1, "诉讼费", 267, "6602", 5 },
                    { 1092, 5, "660217", 1, "房产税", 268, "6602", 5 },
                    { 1093, 5, "660218", 1, "车船使用税", 269, "6602", 5 },
                    { 1094, 5, "660219", 1, "土地使用税", 270, "6602", 5 },
                    { 1095, 5, "660220", 1, "印花税", 271, "6602", 5 },
                    { 1096, 5, "660221", 1, "技术转让费", 272, "6602", 5 },
                    { 1097, 5, "660222", 1, "矿产资源补偿费", 273, "6602", 5 },
                    { 1098, 5, "660223", 1, "研究费用", 274, "6602", 5 },
                    { 1099, 5, "660224", 1, "排污费", 275, "6602", 5 },
                    { 1100, 5, "660225", 1, "折旧费", 276, "6602", 5 },
                    { 1101, 5, "660226", 1, "计提福利", 277, "6602", 5 },
                    { 1102, 5, "660227", 1, "职工教育经费", 278, "6602", 5 },
                    { 1103, 5, "660228", 1, "存货盘亏或盘盈", 279, "6602", 5 },
                    { 1104, 5, "660229", 1, "交通费", 280, "6602", 5 },
                    { 1105, 5, "660230", 1, "运杂费", 281, "6602", 5 },
                    { 1106, 5, "660231", 1, "修理费", 282, "6602", 5 },
                    { 1107, 5, "660232", 1, "公积金", 283, "6602", 5 },
                    { 1108, 5, "660233", 1, "社保", 284, "6602", 5 },
                    { 1109, 5, "660234", 1, "汽车费用", 285, "6602", 5 },
                    { 1110, 5, "660235", 1, "服务费", 286, "6602", 5 },
                    { 1111, 5, "660236", 1, "无形资产摊销", 287, "6602", 5 },
                    { 1112, 5, "660237", 1, "招聘费", 288, "6602", 5 },
                    { 1113, 5, "660238", 1, "业务招待费", 289, "6602", 5 },
                    { 1114, 5, "660299", 1, "其他", 290, "6602", 5 },
                    { 1115, 5, "6603", 1, "财务费用", 291, null, 5 },
                    { 1116, 5, "660301", 1, "汇兑损益", 292, "6603", 5 },
                    { 1117, 5, "660302", 1, "利息", 293, "6603", 5 },
                    { 1118, 5, "660303", 1, "手续费", 294, "6603", 5 },
                    { 1119, 5, "660304", 1, "账户管理费", 295, "6603", 5 },
                    { 1120, 5, "660399", 1, "其他", 296, "6603", 5 },
                    { 1121, 5, "6604", 1, "研发费用", 297, null, 5 },
                    { 1122, 5, "660401", 1, "人员人工费用", 298, "6604", 5 },
                    { 1123, 5, "660402", 1, "直接投入费用", 299, "6604", 5 },
                    { 1124, 5, "660403", 1, "折旧费用", 300, "6604", 5 },
                    { 1125, 5, "660404", 1, "无形资产摊销", 301, "6604", 5 },
                    { 1126, 5, "660405", 1, "其他相关费用", 302, "6604", 5 },
                    { 1127, 5, "6701", 1, "资产减值损失", 303, null, 5 },
                    { 1128, 5, "6702", 1, "信用减值损失", 304, null, 5 },
                    { 1129, 5, "6711", 1, "营业外支出", 305, null, 5 },
                    { 1130, 5, "6801", 1, "所得税费用", 306, null, 5 },
                    { 1131, 5, "680101", 1, "当期所得税费用", 307, "6801", 5 },
                    { 1132, 5, "680102", 1, "递延所得税费用", 308, "6801", 5 },
                    { 1133, 5, "6901", 1, "以前年度损益调整", 309, null, 5 }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 825);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 826);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 827);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 828);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 829);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 830);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 831);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 832);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 833);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 834);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 835);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 836);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 837);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 838);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 839);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 840);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 841);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 842);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 843);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 844);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 845);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 846);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 847);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 848);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 849);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 850);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 851);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 852);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 853);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 854);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 855);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 856);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 857);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 858);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 859);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 860);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 861);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 862);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 863);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 864);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 865);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 866);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 867);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 868);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 869);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 870);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 871);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 872);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 873);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 874);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 875);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 876);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 877);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 878);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 879);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 880);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 881);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 882);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 883);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 884);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 885);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 886);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 887);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 888);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 889);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 890);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 891);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 892);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 893);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 894);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 895);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 896);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 897);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 898);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 899);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 900);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 901);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 902);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 903);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 904);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 905);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 906);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 907);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 908);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 909);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 910);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 911);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 912);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 913);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 914);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 915);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 916);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 917);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 918);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 919);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 920);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 921);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 922);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 923);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 924);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 925);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 926);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 927);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 928);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 929);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 930);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 931);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 932);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 933);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 934);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 935);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 936);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 937);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 938);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 939);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 940);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 941);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 942);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 943);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 944);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 945);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 946);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 947);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 948);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 949);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 950);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 951);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 952);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 953);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 954);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 955);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 956);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 957);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 958);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 959);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 960);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 961);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 962);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 963);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 964);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 965);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 966);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 967);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 968);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 969);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 970);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 971);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 972);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 973);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 974);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 975);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 976);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 977);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 978);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 979);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 980);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 981);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 982);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 983);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 984);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 985);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 986);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 987);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 988);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 989);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 990);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 991);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 992);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 993);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 994);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 995);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 996);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 997);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 998);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 999);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1000);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1001);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1002);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1003);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1004);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1005);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1006);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1007);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1008);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1009);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1010);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1011);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1012);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1013);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1014);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1015);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1016);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1017);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1018);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1019);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1020);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1021);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1022);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1023);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1024);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1025);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1026);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1027);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1028);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1029);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1030);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1031);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1032);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1033);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1034);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1035);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1036);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1037);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1038);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1039);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1040);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1041);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1042);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1043);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1044);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1045);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1046);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1047);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1048);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1049);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1050);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1051);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1052);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1053);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1054);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1055);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1056);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1057);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1058);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1059);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1060);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1061);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1062);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1063);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1064);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1065);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1066);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1067);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1068);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1069);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1070);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1071);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1072);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1073);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1074);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1075);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1076);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1077);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1078);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1079);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1080);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1081);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1082);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1083);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1084);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1085);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1086);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1087);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1088);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1089);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1090);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1091);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1092);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1093);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1094);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1095);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1096);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1097);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1098);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1099);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1100);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1101);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1102);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1103);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1104);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1105);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1106);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1107);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1108);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1109);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1110);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1111);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1112);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1113);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1114);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1115);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1116);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1117);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1118);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1119);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1120);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1121);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1122);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1123);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1124);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1125);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1126);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1127);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1128);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1129);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1130);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1131);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1132);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1133);
        }
    }
}
