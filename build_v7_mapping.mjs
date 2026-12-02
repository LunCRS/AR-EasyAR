import fs from "node:fs/promises";
import { Workbook, SpreadsheetFile } from "@oai/artifact-tool";

const outputDir = "/Users/huangruiqing/Desktop/AR-EasyAR/outputs/v7_model_mapping";
const outputPath = `${outputDir}/V7建筑类型与模型类别映射.xlsx`;

const rows = [
  [0, "书架", "81 Bookshelf", "已映射", ""],
  [1, "井盖", "84 Manhole", "已映射", ""],
  [2, "交通工具", "23 交通工具", "已映射", ""],
  [3, "健身器材", "21 健身器材", "已映射", ""],
  [4, "剪刀", "20 剪刀", "已映射", ""],
  [5, "台灯", "70 台灯 蒋介石办公室", "已映射", ""],
  [6, "售卖机", "78 自动贩卖机", "已映射", ""],
  [7, "商铺", "48 商铺；85 PebbleHouse", "扩展归并", "PebbleHouse 作为小型建筑类资产使用"],
  [8, "地毯", "6 电梯地毯；10 红地毯；19 灰地毯；45 浅棕灰色地毯", "扩展归并", "不同颜色与场景的地毯共用该检测类别"],
  [9, "垃圾桶", "29 蓝色垃圾桶", "已映射", ""],
  [10, "天", "—", "暂无资产", "暂无具有天空特征的 V7 类别"],
  [11, "室内地面", "4 地砖；38 木地板；68 宿舍走廊地；72 体育馆木地板", "扩展归并", "均为可通行的室内地面"],
  [12, "室内地面指示", "57 室内地面指示", "已映射", ""],
  [13, "座椅", "1 操场椅子；30 蓝塑料椅；46 软椅子蓝；47 沙发蓝；75 硬椅子红", "扩展归并", "不同外观均保留座椅的核心特征"],
  [14, "救生圈", "24 救生圈", "已映射", ""],
  [15, "旗子", "42 旗子", "已映射", ""],
  [16, "木桩", "40 木桩栅栏", "已映射", ""],
  [17, "栏杆", "25 栏杆1；26 栏杆2；27 栏杆3；28 栏杆4；62 树底白栅栏", "扩展归并", "均具有围挡或栏杆外观"],
  [18, "树", "58 树底1；59 树底2；60 树底3；61 树底4；63 树干；87 TreePark", "扩展归并", "树的不同部位和完整树资产"],
  [19, "桌", "11 红木桌；17 饭桌；39 木纹餐桌；43 浅木纹方桌；44 浅木纹椭圆桌；71 梯形浅木纹方桌", "扩展归并", "不同形状、材质的桌子"],
  [20, "水泥路", "18 灰地；32 路面；66 宿舍门口路；77 砖路", "扩展归并", "均用作硬质可通行路面"],
  [21, "水面", "64 水；65 水（红豆汤）", "扩展归并", "仅在视觉上作为液体表面使用"],
  [22, "消防栓", "83 HydrantHouse", "已映射", ""],
  [23, "灌木丛", "9 灌木", "已映射", ""],
  [24, "物质塔", "79 BinAltar", "待确认", "请根据 BinAltar 的实际模型外观确认"],
  [25, "石块地面", "56 石头纹路地面", "已映射", ""],
  [26, "石头", "50 石头；51 石头2；52 石头横阶；55 石头墙面；67 宿舍门口石头；82 Brick", "扩展归并", "石材、石块和砖块类资产"],
  [27, "石头地面", "53 石头路；54 石头路2", "扩展归并", "石材铺装的地面"],
  [28, "石礅", "49 石墩", "已映射", ""],
  [29, "管道", "7 管道1；8 管道2", "扩展归并", ""],
  [30, "细长草地", "73 细长草地", "已映射", ""],
  [31, "绿植", "35 绿植 蒋介石办公室；36 绿植2；37 绿植块；74 叶子", "扩展归并", "叶子和不同绿植资产共用植被类别"],
  [32, "花", "13 花2；14 花3；15 花4；16 花5；86 RedFlowerPark", "扩展归并", "不同颜色或外观的花卉"],
  [33, "草地", "2 草地；3 草地2", "扩展归并", ""],
  [34, "跑道", "12 红色跑道", "扩展归并", "补齐原先未映射的跑道类别"],
  [35, "路灯", "31 路灯", "已映射", ""],
  [36, "路牌", "33 路牌", "已映射", ""],
  [37, "路障", "34 路障", "已映射", ""],
  [38, "键盘", "5 电梯按键；22 键盘", "扩展归并", "按键面板与键盘仅作为按钮/按键类近似资产"],
  [39, "黑天鹅", "—", "暂无资产", "BlackCat 不应归为黑天鹅"],
];

const unmatched = [
  [41, "苹果", "没有水果或通用杂物模型类别"],
  [69, "塑料半透明墙", "没有墙体或建筑构件模型类别"],
  [76, "邮箱", "不应归为垃圾桶"],
  [80, "BlackCat", "与黑天鹅的类别和外形差异过大"],
];

const workbook = Workbook.create();
const sheet = workbook.worksheets.add("映射表");
sheet.showGridLines = false;
sheet.tabColor = "#1F4E78";

sheet.getRange("A1:E1").merge();
sheet.getRange("A1").values = [["V7 建筑类型与 40 类模型检测类别映射"]];
sheet.getRange("A2:E2").merge();
sheet.getRange("A2").values = [["用途：检测到模型类别后，从对应 V7 建筑池中选择外观不同但语义和特征相近的资产。"]];
sheet.getRange("A3:E3").merge();
sheet.getRange("A3").values = [["汇总：38 个类别有可用 V7 资产；2 个类别暂无合适资产；4 个 V7 资产暂不建议强行归并。"]];

sheet.getRange("A5:E5").values = [["模型索引", "模型检测类别", "可选 V7 建筑类型（序号 + 名称）", "映射状态", "说明"]];
sheet.getRange(`A6:E${5 + rows.length}`).values = rows;

const lowerTitle = 7 + rows.length;
sheet.getRange(`A${lowerTitle}:C${lowerTitle}`).merge();
sheet.getRange(`A${lowerTitle}`).values = [["暂不建议归并的 V7 建筑类型"]];
sheet.getRange(`A${lowerTitle + 1}:C${lowerTitle + 1}`).values = [["V7 序号", "V7 建筑类型", "暂不归并原因"]];
sheet.getRange(`A${lowerTitle + 2}:C${lowerTitle + 1 + unmatched.length}`).values = unmatched;

const title = sheet.getRange("A1:E1");
title.format = { fill: "#FFFFFF", font: { name: "Arial", size: 15, bold: true, color: "#1F1F1F" }, horizontalAlignment: "left", verticalAlignment: "center" };
sheet.getRange("A1:E1").format.rowHeight = 28;
sheet.getRange("A2:E3").format = { font: { name: "Arial", size: 10, italic: true, color: "#5B6573" }, horizontalAlignment: "left", verticalAlignment: "center", wrapText: false };
sheet.getRange("A2:E3").format.rowHeight = 19;

const headers = sheet.getRange("A5:E5");
headers.format = { fill: "#1F4E78", font: { name: "Arial", size: 10, bold: true, color: "#FFFFFF" }, horizontalAlignment: "center", verticalAlignment: "center", wrapText: true, borders: { preset: "all", style: "thin", color: "#FFFFFF" } };
headers.format.rowHeight = 30;
const body = sheet.getRange(`A6:E${5 + rows.length}`);
body.format = { font: { name: "Arial", size: 10, color: "#1F1F1F" }, verticalAlignment: "center", wrapText: true, borders: { preset: "inside", style: "thin", color: "#D9E2F3" } };
sheet.getRange(`A6:A${5 + rows.length}`).format.horizontalAlignment = "center";
sheet.getRange(`D6:D${5 + rows.length}`).format.horizontalAlignment = "center";
sheet.getRange(`A6:E${5 + rows.length}`).format.rowHeight = 34;

const pendingStart = 6 + 10;
sheet.getRange(`A${pendingStart}:E${pendingStart}`).format.fill = "#FFF2CC";
sheet.getRange(`A${pendingStart + 14}:E${pendingStart + 14}`).format.fill = "#FFF2CC";
sheet.getRange(`A${pendingStart + 29}:E${pendingStart + 29}`).format.fill = "#FFF2CC";
sheet.getRange(`A${pendingStart + 30}:E${pendingStart + 30}`).format.fill = "#FFF2CC";

const lowerHeading = sheet.getRange(`A${lowerTitle}:C${lowerTitle}`);
lowerHeading.format = { fill: "#D9EAF7", font: { name: "Arial", size: 11, bold: true, color: "#1F1F1F" }, horizontalAlignment: "left", verticalAlignment: "center" };
lowerHeading.format.rowHeight = 24;
const lowerHeaders = sheet.getRange(`A${lowerTitle + 1}:C${lowerTitle + 1}`);
lowerHeaders.format = { fill: "#5B9BD5", font: { name: "Arial", size: 10, bold: true, color: "#FFFFFF" }, horizontalAlignment: "center", verticalAlignment: "center", borders: { preset: "all", style: "thin", color: "#FFFFFF" } };
const lowerBody = sheet.getRange(`A${lowerTitle + 2}:C${lowerTitle + 1 + unmatched.length}`);
lowerBody.format = { fill: "#FCE4D6", font: { name: "Arial", size: 10, color: "#1F1F1F" }, verticalAlignment: "center", wrapText: true, borders: { preset: "inside", style: "thin", color: "#E7B8A4" } };
sheet.getRange(`A${lowerTitle + 2}:A${lowerTitle + 1 + unmatched.length}`).format.horizontalAlignment = "center";
lowerBody.format.rowHeight = 27;

sheet.getRange("A:A").format.columnWidth = 12;
sheet.getRange("B:B").format.columnWidth = 17;
sheet.getRange("C:C").format.columnWidth = 67;
sheet.getRange("D:D").format.columnWidth = 14;
sheet.getRange("E:E").format.columnWidth = 34;
sheet.freezePanes.freezeRows(5);

workbook.recalculate();
const check = await workbook.inspect({ kind: "table", range: `映射表!A1:E${lowerTitle + 1 + unmatched.length}`, include: "values,formulas", tableMaxRows: 60, tableMaxCols: 5 });
console.log(check.ndjson);
const errors = await workbook.inspect({ kind: "match", searchTerm: "#REF!|#DIV/0!|#VALUE!|#NAME\\?|#N/A|#NUM!|#NULL!|#SPILL!|#CALC!", options: { useRegex: true, maxResults: 50 }, summary: "final formula error scan" });
console.log(errors.ndjson);

const preview = await workbook.render({ sheetName: "映射表", range: `A1:E${lowerTitle + 1 + unmatched.length}`, scale: 1 });
await fs.mkdir(outputDir, { recursive: true });
await fs.writeFile(`${outputDir}/preview.png`, new Uint8Array(await preview.arrayBuffer()));
const file = await SpreadsheetFile.exportXlsx(workbook);
await file.save(outputPath);
console.log(outputPath);
