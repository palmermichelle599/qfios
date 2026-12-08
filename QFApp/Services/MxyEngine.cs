using System;
using System.Collections.Generic;
using System.Linq;

namespace QFApp.Services;

// MXY 单特类计算内核（纯 C#，不依赖 MAUI，便于单测/移植）
//
// 已验证的规则（对照 MXY 实测输出）：
//   号码类公式结果 = (Σ各属性取值 + 常量) mod 49   （余 0 记 49）
//   属性：合=各位数字和、合尾=合%10、尾=n%10、头=n/10、段=ceil(n/7)、
//         肖=((n-1)%12)+1（相对值，1=当年生肖）、波=红0蓝1绿2
//         肖位=实际生肖（鼠1…猪12），随年份旋转
//         五行=按甲子偏移取源码表（60 年一轮）
//
// 2026-12-01 由 Dth742 源码 + MXY 实测输出双向确认：
//   生肖只是“数字”（01肖…12肖），永不随年份变；
//   肖位是“实际生肖”（鼠…猪），必须随年份旋转；
//   波色永不变化；五行按甲子旋转。详见 MXY逆向笔记.md 末节。
//   结果综合：每组 N 行 → 取组内出现次数 ≥ minCount 的号码 → 跨组累计
public static class MxyEngine
{
    // 平码位置序号
    private static readonly string[] CN = { "一", "二", "三", "四", "五", "六" };

    // 生肖显示名：按年份取（1=当年生肖，2=往前一位 …）。2026 马年 → 马蛇龙兔虎牛鼠猪狗鸡猴羊
    public static string[] ShengXiaoNames(int year)
    {
        string[] all = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };
        int r = YearRank(year);
        string[] res = new string[12];
        for (int i = 0; i < 12; i++) res[i] = all[(r - 1 - i + 24) % 12];
        return res;
    }

    /// <summary>当年生肖在「鼠1…猪12」里的排名。2020 鼠年 → 1，2026 马年 → 7。</summary>
    public static int YearRank(int year) => ((year - 2020) % 12 + 12) % 12 + 1;

    public static string YearAnimal(int year)
    {
        string[] all = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };
        return all[YearRank(year) - 1];
    }

    // 五行源码表（Dth742 BaseData.cpp 的 BYTE600 newByte600[9]，木1 水2 火3 土4 金5）
    // 索引 = 甲子偏移 + 号码，甲子偏移 = (64 - year) % 60；取值再 %5 得到 App 的 0..4
    private static readonly int[] WxSource =
    {
        5, 5, 2, 2, 1, 1, 3, 3, 4, 4, 2, 2,
        1, 1, 5, 5, 4, 4, 2, 2, 3, 3, 5, 5,
        4, 4, 1, 1, 3, 3, 5, 5, 2, 2, 1, 1,
        3, 3, 4, 4, 2, 2, 1, 1, 5, 5, 4, 4,
        2, 2, 3, 3, 5, 5, 4, 4, 1, 1, 3, 3,
        5, 5, 2, 2, 1, 1, 3, 3, 4, 4, 2, 2,
        1, 1, 5, 5, 4, 4, 2, 2, 3, 3, 5, 5,
        4, 4, 1, 1, 3, 3, 5, 5, 2, 2, 1, 1,
        3, 3, 4, 4, 2, 2, 1, 1, 5, 5, 4, 4,
        2, 2, 3, 3, 5, 5, 4, 4, 1, 1, 3, 3,
    };

    /// <summary>五行值 → 名称：0金 1木 2水 3火 4土（2026 马年实盘五组数据确认）</summary>
    public static readonly string[] WuXingNames = { "金", "木", "水", "火", "土" };

    // ---- 模数：原版「属性决定结果模数」（公式类 → 模） ----

    /// <summary>25 个公式类名（与 Dth742 源码 newshuxingdickBase[25] 一致）</summary>
    public static readonly string[] ClassNames =
    {
        "单特类", "合尾类", "生肖类", "肖位类", "尾数类", "码段类", "模七类", "半波类",
        "头数类", "五行类", "波色类", "单双类", "大小类", "半单双", "合大小", "合单双",
        "尾大小", "模六类", "模四类", "模三类", "合数类", "半头类", "家野类", "半合类", "二四余"
    };

    public static readonly int[] ClassMods =
    {
        49, 10, 12, 12, 10, 7, 7, 6,
        5, 5, 3, 2, 2, 4, 2, 2,
        2, 6, 4, 3, 13, 10, 2, 4, 24
    };

    /// <summary>类名 → 模数；未知返回 0。</summary>
    public static int ModOfClass(string name)
    {
        if (string.IsNullOrEmpty(name)) return 0;
        for (int i = 0; i < ClassNames.Length; i++)
        {
            if (string.Equals(ClassNames[i], name, StringComparison.Ordinal)) return ClassMods[i];
        }
        return 0;
    }

    // 81 个基础属性的模数：顺序已对齐原版 pyindex81，所以可以直接按区间划
    private static readonly int[] BaseAttrMod = BuildBaseAttrMod();

    private static int[] BuildBaseAttrMod()
    {
        int[] m = new int[81];
        for (int i = 0; i < 81; i++) m[i] = 49;      // 单特类：平码/特码数/总分数/上期数/年月日/合
        for (int i = 12; i <= 29; i++) m[i] = 10;    // 合尾类 12-20 + 尾数类 21-29
        for (int i = 30; i <= 43; i++) m[i] = 12;    // 生肖类 30-36 + 肖位类 37-43
        for (int i = 44; i <= 50; i++) m[i] = 7;     // 码段类
        for (int i = 51; i <= 64; i++) m[i] = 5;     // 头数类 51-57 + 五行类 58-64
        for (int i = 65; i <= 71; i++) m[i] = 3;     // 波色类
        return m;
    }

    /// <summary>基础属性下标 → 模数（0..80）。扩展项一律回落到 49，由调用方另指定。</summary>
    public static int ModOfAttribute(int idx)
    {
        if (idx >= 0 && idx < BaseAttrMod.Length) return BaseAttrMod[idx];
        return 49;
    }

    /// <summary>一条公式的模数 = 首项属性的模数（原版由公式类决定）。</summary>
    public static int ModOfTerms(int[] terms)
    {
        if (terms == null || terms.Length == 0) return 49;
        return ModOfAttribute(terms[0]);
    }

    private static readonly Dictionary<int, int[]> WxCache = new Dictionary<int, int[]>();

    /// <summary>某年的五行表（下标=号码，值 0..4 = 金木水火土）。</summary>
    public static int[] WuXingTable(int year)
    {
        if (!WxCache.TryGetValue(year, out int[] arr))
        {
            int off = ((64 - year) % 60 + 60) % 60;
            arr = new int[50];
            for (int n = 1; n <= 49; n++) arr[n] = WxSource[off + n] % 5;
            WxCache[year] = arr;
        }
        return arr;
    }

    private static readonly HashSet<int> Red = new HashSet<int>
    { 1, 2, 7, 8, 12, 13, 18, 19, 23, 24, 29, 30, 34, 35, 40, 45, 46 };
    private static readonly HashSet<int> Blue = new HashSet<int>
    { 3, 4, 9, 10, 14, 15, 20, 25, 26, 31, 36, 37, 41, 42, 47, 48 };

    public static readonly string[] Names;
    private static readonly Dictionary<string, int> Index;
    /// <summary>参数空间上限（0 = 用 Names.Length）。见静态构造里 g_nXyCanshuTotal 的说明。</summary>
    public static int CanshuLimit = 0;
    public static int CanshuMax { get { return (CanshuLimit > 0 && CanshuLimit <= Names.Length) ? CanshuLimit : Names.Length; } }
    // 扩展属性：对应 PartitionData 的分组下标与位置下标
    private static readonly List<int> ExtPart = new List<int>();
    private static readonly List<int> ExtPos = new List<int>();

    static MxyEngine()
    {
        // 81 个基础属性的顺序 = 原版 pyindex81（Dth742 BaseData.cpp 的 m_XyElementNameDA1）：
        // 同类聚集，不是按平码交错。下标就是原版编号，方案/公式/自定义属性都依赖它。
        List<string> names = new List<string>();
        foreach (string c in CN) names.Add("平码" + c);               // 0-5   平码一..六
        names.Add("特码数");                                          // 6
        names.Add("总分数");                                          // 7
        names.Add("上期数");                                          // 8
        names.Add("开奖年");                                          // 9
        names.Add("开奖月");                                          // 10
        names.Add("开奖日");                                          // 11
        foreach (string c in CN) names.Add(c + "合尾");               // 12-17 一合尾..六合尾
        names.Add("特合尾");                                          // 18
        names.Add("总合尾");                                          // 19
        names.Add("期合尾");                                          // 20
        foreach (string c in CN) names.Add("平" + c + "尾");          // 21-26
        names.Add("特码尾");                                          // 27
        names.Add("总分尾");                                          // 28
        names.Add("期数尾");                                          // 29
        foreach (string c in CN) names.Add("平" + c + "肖");          // 30-35
        names.Add("特码肖");                                          // 36
        foreach (string c in CN) names.Add(c + "肖位");               // 37-42 一肖位..六肖位
        names.Add("特肖位");                                          // 43
        foreach (string c in CN) names.Add("平" + c + "段");          // 44-49
        names.Add("特码段");                                          // 50
        foreach (string c in CN) names.Add("平" + c + "头");          // 51-56
        names.Add("特码头");                                          // 57
        foreach (string c in CN) names.Add(c + "五行");               // 58-63 一五行..六五行
        names.Add("特五行");                                          // 64
        foreach (string c in CN) names.Add("平" + c + "波");          // 65-70
        names.Add("特码波");                                          // 71
        foreach (string c in CN) names.Add("平" + c + "合");          // 72-77 平一合..平六合
        names.Add("特码合");                                          // 78
        names.Add("总分合");                                          // 79
        names.Add("期数合");                                          // 80

        // 自定参数：源码 59826-59848 —— 81 之后按「每条参数 7 个位置(一..六/特)」逐个编号，
        // g_nXyCanshuTotal = 81 + 参数条数 × 7。用 XyTables 里的 108 条参数（= 参数.json），
        // 原来这里是手写的 22 组近似（只有 154 个位置），参数空间因此少了一大半。
        for (int q = 0; q < XyTables.ParamCount; q++)
        {
            for (int pi = 0; pi < 7; pi++)
            {
                names.Add(XyAttr.ParamPosName(q, pi));
                ExtPart.Add(q);
                ExtPos.Add(pi);
            }
        }

        Names = names.ToArray();
        // 参数空间上限：源码 g_nXyCanshuTotal = 81 + 自定参数条数*7（BaseData.cpp 59788/59848）。
        // 电脑端数据目录里没有 自定参数.ca5 时，nMaxRow=0 → 上限只有 81，
        // 方案 1024 字节参数表里 >=81 的勾选全部越界作废（查询枚举只数 0..80）。
        // 本版默认沿用全量 Names.Length（不改既有行为）；可用 QFAPP_CANSHU_LIMIT 指定真实上限做对照。
        int lim0;
        string limText = Environment.GetEnvironmentVariable("QFAPP_CANSHU_LIMIT");
        if (!string.IsNullOrEmpty(limText) && int.TryParse(limText, out lim0) && lim0 >= 81 && lim0 <= Names.Length)
            CanshuLimit = lim0;
        // 实测（杀肖1杀最低 40 方案 / 120 期）：全量 837 → 10.8%；上限 326 → 5.8%；上限 81 → 4.2%。
        // 说明电脑端这些方案实际用的是全量参数空间，裁剪只会更差，所以默认不启用。
        // 需要按电脑端 81 / 326 对照时，用 QFAPP_CANSHU_LIMIT 临时指定。
        if (false)
        {
            try
            {
                string ca5 = System.IO.Path.Combine(XyDirs.Root ?? "", "自定参数.ca5");
                if (System.IO.File.Exists(ca5))
                {
                    byte[] all = System.IO.File.ReadAllBytes(ca5);
                    int n = 0;
                    for (int off = 0; off + 720 <= all.Length; off += 720)
                    {
                        int mo = BitConverter.ToInt32(all, off);
                        if (mo > 1 && mo < 50) n++;
                    }
                    CanshuLimit = 81 + n * 7;
                }
                else
                {
                    CanshuLimit = 81;
                }
            }
            catch
            {
                // 读不到按电脑端「没有自定参数」处理
                CanshuLimit = 81;
            }
        }
        Index = new Dictionary<string, int>(Names.Length);
        for (int i = 0; i < Names.Length; i++)
        {
            Index[Names[i]] = i;
        }
    }

    public static int Count => Names.Length;

    public static int Idx(string name) => Index[name];

    public static bool TryIdx(string name, out int idx) => Index.TryGetValue(name, out idx);

    // ---- 基础属性函数 ----
    public static int DigitSum(int n)
    {
        int s = 0;
        while (n > 0)
        {
            s += n % 10;
            n /= 10;
        }
        return s;
    }

    /// <summary>
    /// 生肖取值 = 相对序号 ((n-1) % 12) + 1，1 就是「当年生肖」。
    /// 源码「生肖类」的 12 个值名就叫 01肖…12肖 —— 它是纯数字，永不随年份变。
    /// 实测（2022 老澳 0171 期）：09→9 16→4 20→8 27→3 30→6 42→6 49→1
    /// </summary>
    public static int ShengXiaoOf(int n) => ((n - 1) % 12) + 1;

    /// <summary>外部导入的生肖表覆盖（换肖用，口径是「实际生肖」= 肖位）；null 表示按年份推算</summary>
    public static int[] XiaoOverride;

    /// <summary>
    /// 肖位 = 实际生肖（鼠=1 … 猪=12），必须随年份旋转。
    /// 肖位(n, year) = ((R - s) mod 12) + 1    s = 生肖相对值，R = 当年生肖排名
    /// 实测：2022 虎年(R=3) 42→10、49→3；2026 马年(R=7) 01→7，马=01 13 25 37 49
    /// </summary>
    public static int XiaoWei(int n, int year)
    {
        if (XiaoOverride != null && XiaoOverride.Length > n) return XiaoOverride[n];
        int s = ShengXiaoOf(n);
        return ((YearRank(year) - s) % 12 + 12) % 12 + 1;
    }

    public static int Duan(int n) => (n + 6) / 7;

    public static int Wave(int n) => Red.Contains(n) ? 0 : (Blue.Contains(n) ? 1 : 2);

    /// <summary>五行（0..4），按年份取表。2022 时得到 01/08/09/22… = 0，与实测一致。</summary>
    public static int WuXing(int n, int year) => WuXingTable(year)[n];

    /// <summary>由一期开奖数据算出全部属性值。</summary>
    /// <param name="balls">落球序 6 个平码 + 特码</param>
    /// <param name="sizeOrder">true=大小序（D 类公式），false=落球序（L 类）</param>
    public static int[] Attributes(int[] balls, bool sizeOrder,
        int period, int prevTotal, int year, int month, int day, int prevPeriod = 0)
    {
        int[] v = new int[Names.Length];
        int[] flat = new int[6];
        Array.Copy(balls, flat, 6);
        if (sizeOrder)
        {
            Array.Sort(flat);
        }
        int special = balls[6];
        int total = 0;
        for (int i = 0; i < 7; i++) total += balls[i];

        // 按原版 81 属性顺序逐项填（属性之间不再有固定偏移，直接按名字取下标）
        for (int i = 0; i < 6; i++)
        {
            int n = flat[i];
            string c = CN[i];
            v[Index["平码" + c]] = n;
            v[Index[c + "合尾"]] = DigitSum(n) % 10;
            v[Index["平" + c + "尾"]] = n % 10;
            v[Index["平" + c + "肖"]] = ShengXiaoOf(n);
            v[Index[c + "肖位"]] = XiaoWei(n, year);
            v[Index["平" + c + "段"]] = Duan(n);
            v[Index["平" + c + "头"]] = n / 10;
            v[Index[c + "五行"]] = WuXing(n, year);
            v[Index["平" + c + "波"]] = Wave(n);
            v[Index["平" + c + "合"]] = DigitSum(n);
        }

        v[Index["特码数"]] = special;
        v[Index["特合尾"]] = DigitSum(special) % 10;
        v[Index["特码尾"]] = special % 10;
        v[Index["特码肖"]] = ShengXiaoOf(special);
        v[Index["特肖位"]] = XiaoWei(special, year);
        v[Index["特码段"]] = Duan(special);
        v[Index["特码头"]] = special / 10;
        v[Index["特五行"]] = WuXing(special, year);
        v[Index["特码波"]] = Wave(special);
        v[Index["特码合"]] = DigitSum(special);

        v[Index["期数合"]] = DigitSum(period);
        v[Index["期数尾"]] = period % 10;
        v[Index["期合尾"]] = DigitSum(period) % 10;
        v[Index["总分合"]] = DigitSum(total);
        v[Index["总分尾"]] = total % 10;
        v[Index["总合尾"]] = DigitSum(total) % 10;
        v[Index["总分数"]] = total;
        // 源码 BaseData.cpp:17760：参数下标 8 = m_nTimes（该行期号），不是上期和值
        v[Index["上期数"]] = prevPeriod > 0 ? prevPeriod : period;
        v[Index["开奖年"]] = year;
        v[Index["开奖月"]] = month;
        v[Index["开奖日"]] = day;

        int extBase = Names.Length - ExtPart.Count;
        for (int k = 0; k < ExtPart.Count; k++)
        {
            int pos = ExtPos[k];
            int num = pos < 6 ? flat[pos] : special;
            v[extBase + k] = XyAttr.ParamValue(ExtPart[k], pos, num);
        }
        return v;
    }

    /// <summary>单条公式求值：terms 为属性下标，+ const，mod 49（0→49）。</summary>
    public static int Eval(int[] attrs, int[] terms, int constValue)
    {
        int s = constValue;
        for (int i = 0; i < terms.Length; i++)
        {
            s += attrs[terms[i]];
        }
        int r = s % 49;
        if (r < 0) r += 49;
        return r == 0 ? 49 : r;
    }

    /// <summary>按指定模求值（原版不同属性类型用不同模：号码49、生肖/肖位12、尾10、头5、波3）。</summary>
    public static int EvalMod(int[] attrs, int[] terms, int constValue, int mod)
    {
        return EvalMod(attrs, terms, constValue, mod, null);
    }

    /// <summary>带符号的求值：signs[i] &lt; 0 表示该项是减项（原版负数参数项）。</summary>
    public static int EvalMod(int[] attrs, int[] terms, int constValue, int mod, int[] signs)
    {
        int s = constValue;
        for (int i = 0; i < terms.Length; i++)
        {
            int v = attrs[terms[i]];
            s += (signs != null && i < signs.Length && signs[i] < 0) ? -v : v;
        }
        int r = s % mod;
        while (r <= 0) r += mod;
        return r;
    }

    /// <summary>生成公式池：固定 期数合+总分合，另取 3 个互不相同的其余属性，常量 1。</summary>
    public static List<int[]> BuildPool()
    {
        int head1 = Idx("期数合"), head2 = Idx("总分合");
        List<int> free = new List<int>();
        for (int i = 0; i < Names.Length; i++)
        {
            if (i != head1 && i != head2) free.Add(i);
        }
        List<int[]> pool = new List<int[]>(free.Count * (free.Count - 1) * (free.Count - 2) / 6);
        for (int a = 0; a < free.Count; a++)
        {
            for (int b = a + 1; b < free.Count; b++)
            {
                for (int c = b + 1; c < free.Count; c++)
                {
                    pool.Add(new[] { head1, head2, free[a], free[b], free[c] });
                }
            }
        }
        return pool;
    }

    /// <summary>随机生成公式库：期数合+总分合 + 3 个互不相同属性 + 常量 1。</summary>
    public static List<int[]> BuildRandomPool(int count, int seed)
    {
        int head1 = Idx("期数合"), head2 = Idx("总分合");
        List<int> free = new List<int>();
        for (int i = 0; i < Names.Length; i++)
        {
            if (i != head1 && i != head2) free.Add(i);
        }
        Random rnd = new Random(seed);
        HashSet<string> seen = new HashSet<string>();
        List<int[]> pool = new List<int[]>(count);
        int guard = 0;
        while (pool.Count < count && guard < count * 20)
        {
            guard++;
            int a = free[rnd.Next(free.Count)];
            int b = free[rnd.Next(free.Count)];
            int c = free[rnd.Next(free.Count)];
            if (a == b || b == c || a == c) continue;
            int[] tri = new[] { a, b, c };
            Array.Sort(tri);
            string key = tri[0] + "," + tri[1] + "," + tri[2];
            if (!seen.Add(key)) continue;
            pool.Add(new[] { head1, head2, tri[0], tri[1], tri[2] });
        }
        return pool;
    }

    /// <summary>对整个公式池求值。</summary>
    /// <summary>
    /// 批量求值。模数由调用方给（= 公式类的模），原版绝不分项取模。
    /// 默认 49 保持既有行为。
    /// </summary>
    public static int[] EvalAll(int[] attrs, List<int[]> pool, int mod = 49)
    {
        int[] res = new int[pool.Count];
        for (int i = 0; i < pool.Count; i++)
        {
            res[i] = EvalMod(attrs, pool[i], 1, mod);
        }
        return res;
    }

    /// <summary>给一组属性下标求模数（扩展项按 XyAttr 自己的模）。</summary>
    public static int ModOfExtItem(int id)
    {
        return XyAttr.ModOfItem(id);
    }

    /// <summary>直接分组统计 + 结果综合：每组 size 行，取组内次数 ≥ minCount 的号码，跨组累计。</summary>
    public static int[] Synthesize(int[] results, int size = 10, int minCount = 3)
    {
        int[] sel = new int[50];
        int[] cnt = new int[50];
        for (int start = 0; start < results.Length; start += size)
        {
            Array.Clear(cnt, 0, cnt.Length);
            int end = Math.Min(start + size, results.Length);
            for (int i = start; i < end; i++)
            {
                cnt[results[i]]++;
            }
            for (int n = 1; n <= 49; n++)
            {
                if (cnt[n] >= minCount) sel[n]++;
            }
        }
        return sel;
    }

    /// <summary>把分布排成 〖k次〗:01,02 (2码) 文本。</summary>
    public static string Describe(int[] sel)
    {
        List<string> lines = new List<string>();
        for (int k = 0; k <= sel.Length; k++)
        {
            List<int> nums = new List<int>();
            for (int n = 1; n <= 49; n++)
            {
                if (sel[n] == k) nums.Add(n);
            }
            if (nums.Count == 0) continue;
            lines.Add("〖" + k + "次〗: " + string.Join(",", nums.Select(x => x.ToString("00"))) + "  (" + nums.Count + "码)");
        }
        return string.Join("\n", lines);
    }
}
