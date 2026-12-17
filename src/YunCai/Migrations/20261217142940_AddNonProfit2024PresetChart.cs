using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddNonProfit2024PresetChart : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "preset_accounts",
                columns: new[] { "id", "category", "code", "direction", "name", "order_no", "parent_code", "standard" },
                values: new object[,]
                {
                    { 1138, 1, "1001", 1, "现金", 1, null, 6 },
                    { 1139, 1, "1002", 1, "银行存款", 2, null, 6 },
                    { 1140, 1, "1009", 1, "其他货币资金", 3, null, 6 },
                    { 1141, 1, "1101", 1, "短期投资", 4, null, 6 },
                    { 1142, 1, "1102", 2, "短期投资跌价准备", 5, null, 6 },
                    { 1143, 1, "1111", 1, "应收票据", 6, null, 6 },
                    { 1144, 1, "1121", 1, "应收账款", 7, null, 6 },
                    { 1145, 1, "1122", 1, "其他应收款", 8, null, 6 },
                    { 1146, 1, "1131", 2, "坏账准备", 9, null, 6 },
                    { 1147, 1, "1141", 1, "预付账款", 10, null, 6 },
                    { 1148, 1, "1201", 1, "存货", 11, null, 6 },
                    { 1149, 1, "1202", 2, "存货跌价准备", 12, null, 6 },
                    { 1150, 1, "1301", 1, "待摊费用", 13, null, 6 },
                    { 1151, 1, "1401", 1, "长期股权投资", 14, null, 6 },
                    { 1152, 1, "1402", 1, "长期债权投资", 15, null, 6 },
                    { 1153, 1, "1403", 1, "其他长期投资", 16, null, 6 },
                    { 1154, 1, "1421", 2, "长期投资减值准备", 17, null, 6 },
                    { 1155, 1, "1501", 1, "固定资产", 18, null, 6 },
                    { 1156, 1, "1502", 2, "累计折旧", 19, null, 6 },
                    { 1157, 1, "1505", 1, "在建工程", 20, null, 6 },
                    { 1158, 1, "1506", 1, "文物资源", 21, null, 6 },
                    { 1159, 1, "1509", 1, "固定资产清理", 22, null, 6 },
                    { 1160, 1, "1601", 1, "无形资产", 23, null, 6 },
                    { 1161, 1, "1602", 2, "累计摊销", 24, null, 6 },
                    { 1162, 1, "1701", 1, "长期待摊费用", 25, null, 6 },
                    { 1163, 1, "1801", 1, "受托代理资产", 26, null, 6 },
                    { 1164, 2, "2101", 2, "短期借款", 27, null, 6 },
                    { 1165, 2, "2201", 2, "应付票据", 28, null, 6 },
                    { 1166, 2, "2202", 2, "应付账款", 29, null, 6 },
                    { 1167, 2, "2203", 2, "预收账款", 30, null, 6 },
                    { 1168, 2, "2204", 2, "应付职工薪酬", 31, null, 6 },
                    { 1169, 2, "2206", 2, "应交税费", 32, null, 6 },
                    { 1170, 2, "2209", 2, "其他应付款", 33, null, 6 },
                    { 1171, 2, "2301", 2, "预提费用", 34, null, 6 },
                    { 1172, 2, "2501", 2, "长期借款", 35, null, 6 },
                    { 1173, 2, "2502", 2, "长期应付款", 36, null, 6 },
                    { 1174, 2, "2503", 2, "预计负债", 37, null, 6 },
                    { 1175, 2, "2601", 2, "受托代理负债", 38, null, 6 },
                    { 1176, 3, "3101", 2, "非限定性净资产", 39, null, 6 },
                    { 1177, 3, "3102", 2, "限定性净资产", 40, null, 6 },
                    { 1178, 3, "3201", 2, "以前年度净资产调整", 41, null, 6 },
                    { 1179, 5, "4101", 2, "捐赠收入", 42, null, 6 },
                    { 1180, 5, "4201", 2, "会费收入", 43, null, 6 },
                    { 1181, 5, "4301", 2, "提供服务收入", 44, null, 6 },
                    { 1182, 5, "4401", 2, "政府补助收入", 45, null, 6 },
                    { 1183, 5, "4501", 2, "商品销售收入", 46, null, 6 },
                    { 1184, 5, "4601", 2, "投资收益", 47, null, 6 },
                    { 1185, 5, "4701", 2, "总部拨款收入", 48, null, 6 },
                    { 1186, 5, "4901", 2, "其他收入", 49, null, 6 },
                    { 1187, 5, "5101", 1, "业务活动成本", 50, null, 6 },
                    { 1188, 5, "5201", 1, "税金及附加", 51, null, 6 },
                    { 1189, 5, "5301", 1, "管理费用", 52, null, 6 },
                    { 1190, 5, "5401", 1, "筹资费用", 53, null, 6 },
                    { 1191, 5, "5501", 1, "资产减值损失", 54, null, 6 },
                    { 1192, 5, "5601", 1, "所得税费用", 55, null, 6 },
                    { 1193, 5, "5901", 1, "其他费用", 56, null, 6 },
                    { 1194, 2, "220601", 2, "增值税", 57, "2206", 6 },
                    { 1195, 2, "220602", 2, "企业所得税", 58, "2206", 6 },
                    { 1196, 2, "220603", 2, "房产税", 59, "2206", 6 },
                    { 1197, 2, "220604", 2, "个人所得税", 60, "2206", 6 },
                    { 1198, 2, "220605", 2, "城市维护建设税", 61, "2206", 6 },
                    { 1199, 2, "220606", 2, "教育费附加", 62, "2206", 6 },
                    { 1200, 5, "420101", 2, "团体会费", 63, "4201", 6 },
                    { 1201, 5, "420102", 2, "个人会费", 64, "4201", 6 },
                    { 1202, 5, "430101", 2, "学杂费收入", 65, "4301", 6 },
                    { 1203, 5, "430102", 2, "医疗收入", 66, "4301", 6 },
                    { 1204, 5, "430103", 2, "培训收入", 67, "4301", 6 },
                    { 1205, 5, "530101", 1, "工资奖金", 68, "5301", 6 },
                    { 1206, 5, "530102", 1, "福利费", 69, "5301", 6 },
                    { 1207, 5, "530103", 1, "社会保障费", 70, "5301", 6 },
                    { 1208, 5, "530104", 1, "办公费", 71, "5301", 6 },
                    { 1209, 5, "530105", 1, "水电费", 72, "5301", 6 },
                    { 1210, 5, "530106", 1, "差旅费", 73, "5301", 6 },
                    { 1211, 5, "530107", 1, "折旧费", 74, "5301", 6 },
                    { 1212, 5, "530108", 1, "离退休人员工资补助", 75, "5301", 6 },
                    { 1213, 5, "530109", 1, "中介费", 76, "5301", 6 },
                    { 1214, 5, "530110", 1, "业务招待费", 77, "5301", 6 },
                    { 1215, 5, "530111", 1, "广告费和业务宣传费", 78, "5301", 6 },
                    { 1216, 5, "530112", 1, "通讯费", 79, "5301", 6 },
                    { 1217, 5, "530113", 1, "修理费", 80, "5301", 6 },
                    { 1218, 5, "530114", 1, "租赁费", 81, "5301", 6 },
                    { 1219, 5, "530115", 1, "公积金", 82, "5301", 6 },
                    { 1220, 5, "530116", 1, "汽车费用", 83, "5301", 6 },
                    { 1221, 5, "530117", 1, "待摊费用摊销", 84, "5301", 6 },
                    { 1222, 5, "530118", 1, "工会经费", 85, "5301", 6 },
                    { 1223, 5, "530119", 1, "研究费用", 86, "5301", 6 },
                    { 1224, 5, "530199", 1, "其他", 87, "5301", 6 },
                    { 1225, 5, "540101", 1, "借款费用", 88, "5401", 6 },
                    { 1226, 5, "540102", 1, "汇兑损失", 89, "5401", 6 },
                    { 1227, 5, "540103", 1, "活动费", 90, "5401", 6 },
                    { 1228, 5, "540104", 1, "宣传资料费", 91, "5401", 6 },
                    { 1229, 5, "540105", 1, "其他", 92, "5401", 6 }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1138);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1139);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1140);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1141);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1142);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1143);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1144);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1145);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1146);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1147);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1148);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1149);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1150);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1151);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1152);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1153);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1154);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1155);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1156);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1157);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1158);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1159);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1160);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1161);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1162);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1163);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1164);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1165);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1166);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1167);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1168);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1169);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1170);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1171);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1172);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1173);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1174);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1175);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1176);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1177);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1178);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1179);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1180);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1181);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1182);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1183);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1184);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1185);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1186);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1187);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1188);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1189);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1190);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1191);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1192);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1193);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1194);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1195);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1196);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1197);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1198);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1199);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1200);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1201);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1202);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1203);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1204);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1205);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1206);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1207);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1208);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1209);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1210);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1211);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1212);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1213);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1214);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1215);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1216);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1217);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1218);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1219);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1220);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1221);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1222);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1223);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1224);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1225);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1226);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1227);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1228);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1229);
        }
    }
}
