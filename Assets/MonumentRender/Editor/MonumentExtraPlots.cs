using System;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace MonumentRender.Editor
{
    internal static partial class MonumentModuleBuilder
    {
        // Each row is a composition: label | shape X Z width depth height [base offset].
        private static readonly string[] ExtraPlots =
        {
            "体育馆木地板|坪 0 -.60 2.65 1.36 .08;阶 0 .79 2.48 1.03 .69;亭 -1.03 .14 .66 .56 .83",
            "台灯 蒋介石办公室|灯 -.37 .21 1.66 1.46 2.05;台 .85 -.62 .64 .48 .48",
            "叶子|叶 -.36 .34 1.87 1.55 1.23;岔 .18 -.68 2 1.05 .06;花 1.04 .75 .68 .65 .56",
            "地砖（尚科2楼）|格 0 0 2.78 2.78 .05;亭 -.74 .66 .94 .94 1.08;亭 .72 -.42 .84 .84 1.39",
            "塑料半透明墙|折 0 .17 2.34 1.65 1.28;屋 .83 -.73 .82 .72 .78",
            "宿舍走廊地|廊 -.67 .05 .87 2.51 1.35;院 .63 .63 1.28 1.35 .59",
            "宿舍门口石头|门 -.41 .71 1.29 .79 1.49;石 .78 -.39 .88 .89 .64;石 -.85 -.54 .64 .53 .43;阶 -.38 .03 .87 .72 .27",
            "宿舍门口路|坡 0 -.65 1.02 1.32 .38;门 0 .62 1.29 .66 1.63 .38;墙 -.78 -.55 .18 1.43 .49;台 .92 .54 .71 .94 .52",
            "操场椅子|座 -.28 .58 2.21 1.43 1.04;屋 1.01 -.68 .77 .71 1.17",
            "木地板|坪 .24 -.31 2.39 1.91 .26;屋 -.64 .77 1.14 1.07 1.21;阶 .91 .88 .82 .80 .35",
            "木桩栅栏|桩 0 .13 2.57 2.32 .67;门 0 -.98 .93 .34 1.18;亭 .29 .36 1.18 1.08 1.01",
            "木纹餐桌（尚科2楼）|亭 0 .34 2.48 1.12 1.34;台 .68 -.71 1.13 .76 .23;台 -.7 .35 .76 .48 .42",
            "栏杆1|栏 0 0 1.04 2.62 1.18;柱 -.72 -.98 .29 .32 1.36;柱 .72 -.98 .29 .32 1.36",
            "栏杆2|折 0 -.12 1.74 1.73 .64;坡 -.59 -.21 .65 1.67 .50;屋 .67 .77 .86 .69 .86",
            "栏杆3|框 -.36 0 .98 2.45 1.21;柱 .86 .71 .64 .61 1.84",
            "栏杆4|桥 0 .11 2.47 .72 1.04;阶 -1.01 -.72 .62 .78 .68;阶 .99 .78 .64 .74 .67",
            "树干|柱 -.62 .23 .91 .91 2.09;亭 .59 .39 1.21 1.15 1.11;坪 .54 -.65 1.15 .75 .09",
            "树底1|根 0 .11 2.48 2.41 .70;池 0 .11 .81 .81 .09",
            "树底2|桥 -.22 .20 2.22 .85 .88;台 1.03 .49 .71 1.14 .74;石 -.92 -.55 .79 .67 .43",
            "树底3|根 0 .08 2.50 2.45 .41;阶 0 -.63 .94 1.16 .63;柱 0 .32 1.14 1.14 .69",
            "树底4|石 -.35 .29 1.53 1.40 .49;石 -.10 .34 1.15 1.06 .42 .38;屋 .04 .34 .88 .87 1.03 .68;石 .88 -.61 .58 .63 .35",
            "树底白栅栏|桩 -.28 .26 1.97 1.90 .48;树 -.35 .30 .87 .87 1.60;亭 .98 -.62 .78 .78 .88",
            "梯形浅木纹方桌（科道1楼）|斜亭 -.74 .36 1.18 1.33 1.22;斜亭 .72 .05 1.18 1.13 1.54;格 0 -.86 1.68 .69 .06",
            "水|池 -.31 .03 1.72 2.14 .16;亭 .88 .65 1.01 1.14 1.16;步 -.22 -.10 .64 1.82 .12",
            "水（红豆汤）|圆池 -.35 .05 1.83 1.83 .19;亭 .88 .71 1.01 1.06 1.12;卵 .33 -.36 1.45 .68 .18",
            "沙发蓝（科道1楼）|座 0 .57 2.44 1.32 1.26;屋 -.97 -.35 .66 .91 .71;屋 .97 -.35 .66 .91 .71",
            "浅木纹方桌（科道1楼）|亭 -.60 .27 1.43 1.38 1.42;亭 .82 -.51 1.03 1.07 1.02;坪 -.07 -.79 1.32 .74 .06",
            "浅木纹椭圆桌（科道1楼）|圆亭 -.23 .22 2.10 1.28 1.45;阶 -.33 -.70 1.34 .58 .26;台 .94 .86 .76 .73 .34",
            "浅棕灰色地毯（科道1楼）|坪 0 0 1.21 2.64 .05;座 -.86 .23 .63 1.89 .77;座 .86 .23 .63 1.89 .77",
            "灌木|树 -.91 -.58 .73 .66 .64;树 .94 -.25 .73 .67 .57;树 .87 .80 .73 .69 .69;亭 -.24 .69 1.21 1.10 1.02;步 -.21 -.50 .70 1.31 .08",
            "灰地毯 蒋介石办公室|坪 0 -.62 1.27 1.48 .05;屋 0 .60 1.74 1.29 1.53;灯 -.99 -.42 .52 .50 .99;灯 .99 -.42 .52 .50 .99",
            "灰地（科道庭院）|格 0 0 2.66 2.66 .05;台 -.77 .63 .91 1.09 .36;廊 1.01 .25 .67 1.76 1.29",
            "电梯地毯|格 0 -.30 1.42 1.39 .18;框 -.22 .62 1.13 1.12 1.62;台 1.00 -.39 .61 .89 .46",
            "电梯按键|柱 -.87 .45 .62 .62 .90;柱 -.03 .62 .69 .69 1.43;柱 .83 .62 .69 .69 1.92;门 .71 -.44 .89 .62 1.12;阶 -.60 -.59 .87 .76 .33",
            "石墩|柱 -.98 -.68 .43 .43 .50;柱 -.48 -.75 .43 .43 .63;柱 .57 -.72 .43 .43 .57;柱 1.04 -.66 .43 .43 .45;台 -.57 .50 1.05 1.09 .43;亭 .63 .59 1.22 1.13 1.32",
            "石头|石屋 -.52 .30 1.57 1.41 1.59;石屋 .76 .43 .95 1.14 1.02;步 -.01 -.68 .79 1.16 .10",
            "石头2|石 -.26 .49 1.78 1.42 .52;石 -.12 .48 1.47 1.17 .59 .39;石 .08 .48 1.13 .93 .49 .83;亭 .80 -.63 1.03 .91 .96;步 -.65 -.62 .64 1.13 .12",
            "石头墙面|墙 -.71 .16 .52 2.31 1.34;门 .59 .24 1.13 1.04 1.62;院 .49 .79 1.18 .99 .43",
            "石头横阶|阶 -.68 .05 1.28 2.46 .92;台 .55 .72 1.24 1.28 .63;院 .63 -.65 1.16 1.19 .34",
            "石头纹路地面|格 0 -.17 2.73 2.35 .07;岔 0 -.27 2.05 1.62 .10;亭 .65 .80 1.10 1.07 1.11",
            "石头路|卵 -.30 -.25 1.16 2.17 .11;门 -.33 .82 1.02 .71 1.21;亭 .91 .13 .79 1.08 .89",
            "石头路2|坪 0 -.43 2.69 .60 .13;桥 0 .38 2.36 .68 .71;院 .81 .85 1.20 .97 .44",
            "砖路|格 0 -.18 1.32 2.43 .06;屋 -.93 .24 .79 1.29 1.08;屋 .95 -.25 .77 .94 .84;门 .10 .96 .92 .65 1.47",
            "硬椅子红|座 -.56 .62 1.39 1.36 1.27;座 .66 .71 1.03 1.18 1.05;台 0 -.71 1.84 .69 .27",
            "管道1|屋 -.72 .49 1.17 1.20 1.17;管 -.12 .47 1.77 .48 1.64;门 .80 -.55 .91 .75 1.25",
            "管道2|管 -.45 .37 1.73 .44 1.45;管 .28 .76 1.95 .44 1.67;屋 -.42 -.55 .91 .79 .86;台 .84 -.67 .94 .82 .40",
            "红地毯（科道1楼）|坪 0 -.82 1.07 .98 .06;阶 0 -.25 1.18 .82 .47;门 0 .68 1.66 1.17 1.53 .35;柱 -1.00 -.50 .25 .25 .57;柱 1.00 -.50 .25 .25 .57",
            "红木桌 蒋介石办公室|亭 -.25 .48 2.15 1.37 1.58;廊 1.04 -.41 .68 1.47 1.07;台 -.42 .45 1.12 .57 .37",
            "红色跑道|弯 -.29 -.25 2.04 1.78 .08;座 .63 .83 1.51 .97 .92;门 -.64 -.52 .84 .41 1.01",
            "绿植 蒋介石办公室|柱 -.38 .31 .95 .95 .77;叶 -.38 .31 1.46 1.45 1.31 .57;廊 .80 .52 .85 1.66 1.12",
            "绿植2|台 -.65 .20 1.10 1.02 .32;台 .61 .53 1.28 1.27 .53;树 -.65 .21 .86 .85 .81 .32;树 .62 .51 .97 .96 1.04 .53;阶 .68 -.52 .78 .87 .48",
            "绿植块|折 -.45 .35 1.65 1.92 .68;折 .53 -.37 1.69 1.72 .55;亭 .38 .67 .81 .85 1.02",
            "自动贩卖机|柜 -.55 .39 1.19 .88 1.77;柜 .64 .55 .63 .76 1.10;柜 .95 -.46 .64 .63 .85;坪 -.09 -.67 1.68 .72 .05",
            "花2|叶 -.66 .31 1.19 1.25 1.13;叶 .65 .31 1.19 1.25 1.31;柱 0 .36 .72 .72 .35;步 -.03 -.65 .58 1.15 .07",
            "花3|灯 -.91 .51 .62 .64 1.74;灯 .75 .68 .75 .68 2.02;灯 .89 -.55 .61 .61 1.42;花 -.79 -.60 .89 .76 .49;步 0 -.26 .66 1.88 .07",
            "花4|圆亭 -.75 .58 1.18 1.17 1.52;圆亭 .75 .58 1.15 1.18 1.78;桥 0 .49 2.37 .54 .68;花 .01 -.75 1.18 .81 .48",
            "花5|根 0 .23 2.24 2.08 .40;柱 0 .30 .62 .63 1.81;花 .93 -.78 .66 .61 .46",
            "苹果|果屋 -.36 .42 1.60 1.44 1.60;柱 -.28 .41 .22 .23 .43 1.46;台 .84 -.61 .96 .80 .28;步 -.43 -.67 .63 1.02 .08",
            "草地|坡 -.41 .09 1.68 2.24 .53;亭 -.40 .66 1.19 1.01 1.09 .42;步 .74 -.40 .67 1.61 .08",
            "草地2|台 -.75 .52 1.21 1.46 .40;台 .75 .44 1.18 1.44 .73;桥 0 .48 2.36 .55 .84;步 0 -.54 .55 1.25 .09",
            "蓝塑料椅|座 -.49 .39 1.56 1.42 1.35;亭 .68 .41 1.11 1.31 1.17;台 .54 -.68 1.13 .69 .25",
            "蓝色垃圾桶|圆亭 -.72 .30 1.17 1.14 1.40;圆亭 .71 .46 1.14 1.17 1.60;柜 .94 -.74 .68 .66 .80;步 -.02 -.52 .57 1.52 .08",
            "路面|坪 -.31 0 1.54 2.77 .06;格 -.31 -.57 1.46 .64 .08;墙 .49 .02 .15 2.73 .16;屋 .95 .72 .80 .83 1.06",
            "软椅子蓝|果屋 -.37 .52 1.47 1.26 1.47;座 .82 .31 .84 1.42 .76;台 -.36 -.69 1.31 .74 .27",
            "邮箱|柜 -.36 .45 1.20 1.04 1.46;石 -.36 .45 1.22 1.04 .42 1.24;柱 .87 .41 .34 .34 .73;柱 .87 -.09 .34 .34 .67;柱 .87 -.57 .34 .34 .77",
            "黄浅黄饭桌（尚科1楼）|廊 0 .45 2.49 1.14 1.37;台 -.86 -.56 .62 .68 .27;台 0 -.56 .62 .68 .27;台 .86 -.56 .62 .68 .27",
        };

        // One art-directed hue per button, in BaseLabels then ExtraPlots order.
        private static readonly int[] ThemeHues =
        {
            16, 211, 34, 45, 37, 265, 358, 112, 4,
            34, 43, 104, 39, 191, 209, 215, 34, 38, 33, 33, 36, 205, 193, 222, 218, 30, 35, 40, 42, 28, 109, 40, 194, 350, 210, 37, 39, 37, 109, 221, 211, 249, 222, 210, 39, 33, 210, 212, 34, 35, 220, 15, 7, 193, 186, 1, 20, 5, 112, 121, 104, 182, 343, 47, 280, 320, 3, 103, 121, 207, 212, 219, 224, 198, 46
        };
        internal static float ThemeHue(int kind) => ThemeHues[kind];
        internal static string[] Labels => PlotIndex.Labels;

        private static class PlotIndex
        {
            internal static readonly string[] Labels =
                BaseLabels.Concat(ExtraPlots.Select(row => row.Split('|')[0])).ToArray();
        }

        private static void BuildExtra(Transform root, int index, System.Random rng, Material[] materials)
        {
            var parts = ExtraPlots[index].Split('|')[1].Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                var v = parts[i].Split(' ');
                float Read(int j) => float.Parse(v[j], CultureInfo.InvariantCulture);
                BuildShape(root, v[0], Read(1), Read(2), Read(3), Read(4), Read(5),
                    .30f + (v.Length == 7 ? Read(6) : 0), rng, materials, i);
            }
        }

        private static void BuildShape(Transform root, string shape, float x, float z, float w, float d,
            float h, float y, System.Random rng, Material[] m, int index)
        {
            Material body = m[index % 3], trim = m[4], dark = m[2], green = m[3];
            float j = Jitter(rng,.045f);
            void B(string name,float dx,float bottom,float dz,float sx,float sy,float sz,Material mat) =>
                Box(root,name,x+dx,y+bottom+sy/2,z+dz,sx,sy,sz,mat);
            void Round(string name,PrimitiveType type,float dx,float bottom,float dz,float sx,float sy,float sz,Material mat) =>
                Part(root,name,type,new Vector3(x+dx,y+bottom+sy/2,z+dz),
                    new Vector3(sx,type==PrimitiveType.Cylinder ? sy/2 : sy,sz),mat);
            switch (shape)
            {
                case "亭": case "斜亭": case "圆亭": case "灯": case "叶":
                    int posts = shape=="灯" || shape=="叶" ? 1 : 4;
                    for(int p=0;p<posts;p++)
                    {
                        float px=posts==1 ? 0 : ((p&1)==0 ? -.34f:.34f)*w;
                        float pz=posts==1 ? 0 : ((p&2)==0 ? -.34f:.34f)*d;
                        B("Pavilion column",px,0,pz,.10f,h*.84f,.10f,dark);
                        B("Column foot",px,0,pz,.16f,h*.09f,.16f,trim);
                        B("Column capital",px,h*.72f,pz,.15f,h*.11f,.15f,body);
                    }
                    if(shape=="亭") B("Canopy",0,h*.84f,0,w,h*.16f,d,trim);
                    else if(shape=="斜亭")
                    {
                        B("Lower eave",0,h*.80f,0,w,h*.11f,d,trim);
                        B("Upper eave",j,h*.91f,0,w*.76f,h*.09f,d*.79f,body);
                    }
                    else Round("Shaped canopy",shape=="叶" ? PrimitiveType.Sphere : PrimitiveType.Cylinder,
                        j,h*.79f,0,w*.94f,h*.21f,d,shape=="叶" ? green : trim);
                    if (posts == 4)
                    {
                        B("Pavilion dais",0,0,0,w*.87f,h*.06f,d*.84f,dark);
                        B("Under-eave beam",0,h*.78f,0,w*.83f,h*.06f,d*.16f,body);
                    }
                    break;
                case "屋": case "柜": case "石屋": case "果屋":
                    if(shape=="石屋" || shape=="果屋")
                        Round("Rounded house",PrimitiveType.Sphere,0,0,0,w,h,d,body);
                    else B("Building mass",0,0,0,w,h*.88f,d*.94f,body);
                    if(shape=="屋" || shape=="柜") B("Roof cornice",0,h*.88f,0,w,h*.12f,d,trim);
                    B(shape=="柜" ? "Display window" : "Door panel",j,h*.12f,-d*.482f,w*.36f,h*.43f,d*.036f,dark);
                    if(shape=="柜")
                    {
                        B("Slot",0,h*.69f,-d*.482f,w*.58f,h*.07f,d*.036f,trim);
                        B("Display mullion",j,h*.15f,-d*.498f,.034f,h*.37f,.012f,trim);
                    }
                    else
                    {
                        B("Entrance lintel",j,h*.55f,-d*.473f,w*.48f,h*.07f,d*.052f,trim);
                        B("Entrance sill",j,h*.075f,-d*.472f,w*.47f,h*.045f,d*.052f,trim);
                    }
                    if (shape=="屋")
                    {
                        for (int side=-1;side<=1;side+=2)
                            B("Clerestory slit",side*w*.29f,h*.62f,-d*.476f,w*.15f,h*.16f,.032f,dark);
                        B("Facade stringcourse",0,h*.57f,-d*.477f,w*.89f,h*.032f,.038f,trim);
                    }
                    break;
                case "门": case "框": case "廊": case "栏":
                    int frames=shape=="门" ? 1 : 3;
                    for(int p=0;p<frames;p++)
                    {
                        float dz=frames==1 ? 0 : (p-1)*d*.37f;
                        for(int side=-1;side<=1;side+=2)
                            B("Post",side*w*.39f,0,dz,w*.19f,h,d*.15f,dark);
                        if(shape!="栏") B("Lintel",0,h*.84f,dz,w,h*.16f,d*.18f,trim);
                    }
                    if(shape=="廊") B("Continuous canopy",0,h*.90f,0,w,h*.10f,d,trim);
                    if (shape!="栏")
                        for(int side=-1;side<=1;side+=2)
                            B("Pier footing",side*w*.39f,0,0,w*.21f,h*.08f,d*.21f,trim);
                    if(shape=="栏")
                    {
                        B("Raised walkway",0,0,0,w,h*.50f,d,body);
                        for(int side=-1;side<=1;side+=2)
                            B("Rail",side*w*.40f,h*.85f,0,w*.12f,h*.12f,d,trim);
                    }
                    break;
                case "阶": case "坡": case "座":
                    int n=shape=="座" ? 3 : 5;
                    for(int p=0;p<n;p++)
                    {
                        float height=h*(p+1)/n;
                        float dz=((p+.5f)/n-.5f)*d;
                        float tread=Mathf.Min(.034f,height*.20f);
                        B("Terrace riser",0,0,dz,w,height-tread,d/n-.008f,body);
                        B("Individual tread",0,height-tread,dz,w*.975f,tread,d/n-.005f,trim);
                    }
                    if(shape=="座") B("Backrest",0,h*.63f,d*.39f,w,h*.37f,d*.17f,dark);
                    break;
                case "桥":
                    B("Bridge deck",0,h*.78f,0,w,h*.22f,d,trim);
                    for(int side=-1;side<=1;side+=2)
                    {
                        B("Bridge pier",side*w*.34f,0,0,w*.16f,h*.78f,d*.72f,dark);
                        B("Bridge abutment",side*w*.34f,0,0,w*.20f,h*.14f,d*.90f,body);
                        B("Bridge coping",0,h,-side*d*.41f,w*.96f,Mathf.Min(h*.10f,.06f),d*.12f,body);
                        Rod(root,"Brace",new Vector3(x+side*w*.34f,y+h*.17f,z-d*.35f),
                            new Vector3(x+side*w*.10f,y+h*.81f,z-d*.35f),.09f,body);
                    }
                    break;
                case "树": case "花":
                    int clusters=shape=="树" ? 1 : 4;
                    for(int p=0;p<clusters;p++)
                    {
                        float dx=clusters==1 ? j : ((p&1)==0 ? -.24f:.24f)*w+j;
                        float dz=clusters==1 ? 0 : ((p&2)==0 ? -.22f:.22f)*d;
                        float scale=clusters==1 ? 1 : .46f;
                        B("Stem",dx,0,dz,w*.10f,h*.62f,d*.10f,dark);
                        Round("Crown",PrimitiveType.Sphere,dx,h*.37f,dz,w*scale,h*.63f,d*scale,shape=="树" ? green : m[1]);
                    }
                    break;
                case "管":
                    Vector3 a=new Vector3(x-w*.39f,y,z), b=a+Vector3.up*h*.83f, pipeEnd=new Vector3(x+w*.40f,y+h*.83f,z);
                    Rod(root,"Riser",a,b,d*.45f,dark);
                    Rod(root,"Overhead pipe",b,pipeEnd,d*.45f,body);
                    Round("Elbow",PrimitiveType.Sphere,-w*.39f,h*.83f-d*.225f,0,d*.45f,d*.45f,d*.45f,trim);
                    break;
                case "池": case "圆池":
                    if(shape=="圆池")
                    {
                        Round("Basin rim",PrimitiveType.Cylinder,0,0,0,w,h,d,trim);
                        Round("Water color",PrimitiveType.Cylinder,0,h*.82f,0,w*.84f,h*.20f,d*.84f,green);
                    }
                    else
                    {
                        B("Water color",0,0,0,w,h*.45f,d,green);
                        for(int side=-1;side<=1;side+=2)
                        {
                            B("Basin edge",side*w*.46f,0,0,w*.08f,h,d,trim);
                            B("Basin edge",0,0,side*d*.46f,w,h,d*.08f,trim);
                        }
                    }
                    break;
                case "根": case "弯":
                    int count=shape=="根" ? 6 : 7;
                    for(int p=0;p<count;p++)
                    {
                        float angle=(shape=="根" ? 2*Mathf.PI : Mathf.PI)*p/(shape=="根" ? count : count-1)+j;
                        var tile=Part(root,"Radial segment",PrimitiveType.Cube,new Vector3(x+Mathf.Cos(angle)*w*.31f,
                            y+h*.40f,z+Mathf.Sin(angle)*d*.31f),new Vector3(w*.27f,h*.80f,d*.24f),p%2==0 ? body : trim);
                        tile.localRotation=Quaternion.Euler(0,-angle*Mathf.Rad2Deg,0);
                    }
                    break;
                case "折": case "院": case "桩":
                    for(int p=0;p<5;p++)
                    {
                        float dx=(p-2)*w*.19f;
                        if(shape=="桩")
                        {
                            Round("Fence stake",PrimitiveType.Cylinder,dx,0,d*.43f,w*.08f,h*(.84f+p*.035f),d*.09f,trim);
                            if(p!=2) Round("Fence stake",PrimitiveType.Cylinder,dx,0,-d*.43f,w*.08f,h*(.89f+p*.02f),d*.09f,trim);
                        }
                        else B("Wall panel",dx,0,shape=="院" ? d*.41f : (p%2==0 ? -.22f:.22f)*d,w*.23f,h,d*.12f,body);
                    }
                    if(shape!="桩") B("Return wall",-w*.41f,0,0,w*.12f,h,d*.77f,trim);
                    break;
                case "石": case "卵":
                    int stones=shape=="石" ? 1 : 4;
                    for(int p=0;p<stones;p++)
                        Round("Rounded stone",PrimitiveType.Sphere,stones==1 ? j : (p-1.5f)*w*.21f,
                            0,stones==1 ? 0 : Mathf.Sin(p)*d*.20f,w/stones,h*(.93f+p*.02f),d*(stones==1 ? 1:.48f),m[(index+p)%5]);
                    break;
                case "柱":
                    Round("Tower shaft",PrimitiveType.Cylinder,0,0,0,w*.86f,h*.88f,d*.86f,body);
                    Round("Tower cap",PrimitiveType.Cylinder,0,h*.88f,0,w,h*.12f,d,trim);
                    Round("Tower plinth",PrimitiveType.Cylinder,0,0,0,w*.97f,h*.10f,d*.97f,dark);
                    Round("Tower belt",PrimitiveType.Cylinder,0,h*.65f,0,w*.93f,h*.06f,d*.93f,trim);
                    break;
                case "坪": case "格": case "步": case "岔":
                    int rows=shape=="坪" ? 5 : 4, cols=shape=="格" ? 4 : 1;
                    for(int r=0;r<rows;r++)
                        for(int c=0;c<cols;c++)
                        {
                            float dx=((c+.5f)/cols-.5f)*w;
                            if(shape=="步" || shape=="岔") dx+=Mathf.Sin(r*.85f)*w*.18f+j;
                            B("Paving piece",dx,0,((r+.5f)/rows-.5f)*d,w/cols*(shape=="步" || shape=="岔" ? .56f : .96f),
                                h,d/rows*.90f,(r+c)%3==0 ? trim : body);
                        }
                    if(shape=="岔") B("Branch path",w*.24f,0,d*.10f,w*.47f,h*.87f,d*.13f,trim);
                    break;
                default: // Walls and platforms.
                    B("Solid block",0,0,0,w,h*.82f,d,body);
                    B("Edge course",0,h*.82f,0,w,h*.18f,d,trim);
                    break;
            }
        }
    }
}
