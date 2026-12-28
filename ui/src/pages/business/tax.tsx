import { useEffect, useState } from "react";
import { Alert, Button, Card } from "antd";
import { probeExtension, type ExtensionPresence } from "@/lib/tax-extension";

export function TaxLogin() {
    const [plugin, setPlugin] = useState<ExtensionPresence>();

    useEffect(() => {
        let active = true;
        void probeExtension(undefined, "sharedTaxPortal").then((presence) => {
            if (active) setPlugin(presence);
        });
        return () => { active = false; };
    }, []);

    return (
        <Card>
            <div className="flex flex-col items-start gap-4">
                <p>在当前浏览器打开电子税务局，登录与当前账套税号一致的企业，再回到报税页面同步数据。</p>
                <Button type="primary" href="https://12366.chinatax.gov.cn/" target="_blank" rel="noopener noreferrer">
                    打开全国纳税服务平台
                </Button>
                {plugin && !plugin.sharedTaxPortal && <Alert type="warning" showIcon title="请安装或更新云财报税助手，再刷新此页。" />}
                {plugin?.sharedTaxPortal && <span className="text-(--muted-foreground)">云财报税助手已连接</span>}
            </div>
        </Card>
    );
}
