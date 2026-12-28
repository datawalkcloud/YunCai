/**
 * 离线安装教程的分步示意图（内联 SVG）。
 *
 * 用示意图而不是真实截图：真实浏览器截图会随版本变化而过时、也容易误导；
 * 这里只画每一步的「关键动作轮廓」，配合下方文字说明，财务同事照着能看懂。
 * 颜色取中性灰 + 品牌蓝，不依赖主题变量，避免暗色主题下看不清。
 */

type StepProps = { className?: string };

const base = {
    viewBox: "0 0 200 96",
    role: "img" as const,
    className: "w-full max-w-[200px] shrink-0",
};

/** 第 1 步：下载 ZIP，解压到固定文件夹。 */
export function GuideStep1({ className }: StepProps) {
    return (
        <svg {...base} className={`${base.className} ${className ?? ""}`} aria-label="下载安装包并解压到固定文件夹">
            <rect x="8" y="22" width="64" height="52" rx="7" fill="#eff6ff" stroke="#93c5fd" strokeWidth="1.5" />
            <text x="40" y="52" textAnchor="middle" fontSize="13" fontWeight="600" fill="#1d4ed8">
                ZIP
            </text>
            <path d="M80 48 H106" stroke="#94a3b8" strokeWidth="2" strokeLinecap="round" />
            <path d="M106 42 L114 48 L106 54 Z" fill="#94a3b8" />
            <rect x="118" y="34" width="26" height="10" rx="4" fill="#f8fafc" stroke="#94a3b8" strokeWidth="1.5" />
            <rect x="116" y="40" width="72" height="42" rx="6" fill="#f8fafc" stroke="#94a3b8" strokeWidth="1.5" />
            <text x="152" y="66" textAnchor="middle" fontSize="10" fill="#475569">
                固定文件夹
            </text>
        </svg>
    );
}

/** 第 2 步：打开浏览器扩展管理页（地址栏输入 Edge / Chrome 的地址）。 */
export function GuideStep2({ className }: StepProps) {
    return (
        <svg {...base} className={`${base.className} ${className ?? ""}`} aria-label="打开浏览器扩展管理页面">
            <rect x="8" y="14" width="184" height="68" rx="8" fill="#ffffff" stroke="#cbd5e1" strokeWidth="1.5" />
            <path d="M8 32 H192" stroke="#e2e8f0" strokeWidth="1.5" />
            <circle cx="20" cy="23" r="2.6" fill="#f87171" />
            <circle cx="29" cy="23" r="2.6" fill="#fbbf24" />
            <circle cx="38" cy="23" r="2.6" fill="#34d399" />
            <text x="52" y="27" fontSize="9" fill="#64748b">
                扩展管理页面
            </text>
            <rect x="14" y="38" width="172" height="16" rx="5" fill="#f8fafc" stroke="#e2e8f0" strokeWidth="1" />
            <text x="22" y="49" fontSize="8.5" fill="#334155">
                Edge：edge://extensions/
            </text>
            <rect x="14" y="58" width="172" height="16" rx="5" fill="#f8fafc" stroke="#e2e8f0" strokeWidth="1" />
            <text x="22" y="69" fontSize="8.5" fill="#334155">
                Chrome：chrome://extensions/
            </text>
        </svg>
    );
}

/** 第 3 步：打开「开发人员模式」开关。 */
export function GuideStep3({ className }: StepProps) {
    return (
        <svg {...base} className={`${base.className} ${className ?? ""}`} aria-label="打开开发人员模式开关">
            <rect x="8" y="30" width="184" height="40" rx="6" fill="#f8fafc" stroke="#e2e8f0" strokeWidth="1" />
            <text x="20" y="55" fontSize="11" fill="#334155">
                开发人员模式
            </text>
            <rect x="126" y="37" width="52" height="26" rx="13" fill="#2563eb" />
            <circle cx="164" cy="50" r="10" fill="#ffffff" />
            <path d="M96 22 L112 16" stroke="#2563eb" strokeWidth="1.5" strokeDasharray="3 3" />
            <text x="30" y="18" fontSize="9" fill="#64748b">
                打开这里的开关
            </text>
        </svg>
    );
}

/** 第 4 步：点「加载已解压的扩展程序」，选含 manifest.json 的文件夹。 */
export function GuideStep4({ className }: StepProps) {
    return (
        <svg {...base} className={`${base.className} ${className ?? ""}`} aria-label="加载已解压的扩展程序">
            <rect x="8" y="12" width="184" height="26" rx="6" fill="#2563eb" />
            <text x="100" y="29" textAnchor="middle" fontSize="11" fontWeight="600" fill="#ffffff">
                加载已解压的扩展程序
            </text>
            <rect x="40" y="46" width="28" height="10" rx="4" fill="#f8fafc" stroke="#94a3b8" strokeWidth="1.5" />
            <rect x="38" y="52" width="96" height="32" rx="6" fill="#f8fafc" stroke="#94a3b8" strokeWidth="1.5" />
            <text x="86" y="73" textAnchor="middle" fontSize="10" fill="#334155">
                manifest.json
            </text>
            <text x="146" y="73" fontSize="9" fill="#64748b">
                选这个文件夹
            </text>
        </svg>
    );
}

/** 第 5 步：回到云财刷新，点「重新检测」看到已连接。 */
export function GuideStep5({ className }: StepProps) {
    return (
        <svg {...base} className={`${base.className} ${className ?? ""}`} aria-label="返回云财刷新并重新检测">
            <path
                d="M34 44 a15 15 0 1 1 4 10"
                fill="none"
                stroke="#64748b"
                strokeWidth="2.5"
                strokeLinecap="round"
            />
            <path d="M38 34 l0 11 l-11 0" fill="none" stroke="#64748b" strokeWidth="2.5" strokeLinecap="round" strokeLinejoin="round" />
            <rect x="70" y="32" width="122" height="30" rx="15" fill="#ecfdf5" stroke="#86efac" strokeWidth="1.5" />
            <circle cx="88" cy="47" r="5" fill="#16a34a" />
            <text x="100" y="51" fontSize="10.5" fill="#166534">
                报税助手已连接
            </text>
            <text x="28" y="16" fontSize="9" fill="#64748b">
                刷新后点「重新检测」
            </text>
        </svg>
    );
}
