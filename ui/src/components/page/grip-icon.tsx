/** 六点竖向抓手图标：列表排序手柄的通用样式（比四向箭头更克制）。 */
export function GripIcon({ className }: { className?: string }) {
    return (
        <svg
            viewBox="0 0 16 16"
            width="16"
            height="16"
            fill="currentColor"
            className={className}
            aria-hidden="true"
            focusable="false"
        >
            {[3.5, 8, 12.5].map((cy) => (
                <g key={cy}>
                    <circle cx="5.75" cy={cy} r="1.15" />
                    <circle cx="10.25" cy={cy} r="1.15" />
                </g>
            ))}
        </svg>
    )
}
