import { useCallback, useEffect, useRef, useState } from "react";
import { Alert, Button, Card, Flex, Progress, Spin, Tag, Typography } from "antd";
import { managedRequest } from "./managedRequest";
import { detectInstallerOs, fetchManagedInstallers, type ManagedInstaller } from "@/lib/tax-updater-feed";

const POLL_INTERVAL_MS = 1000;
const POLL_TIMEOUT_MS = 30000;

type CheckResult = { version: string; latest: string; available: boolean; browserManaged?: boolean };

type Phase = "checking" | "idle" | "updating" | "success" | "error";

export function ManagedUpdate({ browser }: { browser: "chrome" | "edge" | "other" }) {
  const [check, setCheck] = useState<CheckResult | null>(null);
  const [installers, setInstallers] = useState<ManagedInstaller[]>([]);
  const [phase, setPhase] = useState<Phase>("checking");
  const [statusText, setStatusText] = useState("");
  const [browserManaged, setBrowserManaged] = useState(false);
  const [elapsed, setElapsed] = useState(0);
  const pollingRef = useRef(false);
  const installed = check !== null && check.version !== "";

  useEffect(() => {
    let cancelled = false;
    (async () => {
      let result: CheckResult | null = null;
      let errMsg = "";
      try {
        result = await managedRequest("check");
      } catch (err) {
        errMsg = err instanceof Error ? err.message : String(err);
      }
      let files: ManagedInstaller[] = [];
      try {
        files = await fetchManagedInstallers();
      } catch {
        // 清单缺失或格式不符时忽略，仅不展示下载链接
      }
      if (cancelled) return;
      setCheck(result);
      setInstallers(files);
      setPhase(result ? "idle" : "error");
      setStatusText(errMsg || "无法连接更新服务");
    })();
    return () => {
      cancelled = true;
    };
  }, []);

  const startUpdate = useCallback(async () => {
    if (pollingRef.current || !check) return;
    pollingRef.current = true;
    const target = check.latest;
    setPhase("updating");
    setStatusText("正在下载并安装…");
    setElapsed(0);
    try {
      const res = await managedRequest("update", target);
      if (res.browserManaged) {
        // 浏览器策略/商店托管的插件由浏览器按 updates.xml 自动更新，无需也无需轮询热重载
        setBrowserManaged(true);
        setPhase("success");
        setStatusText("");
        return;
      }
      const startAt = Date.now();
      while (Date.now() - startAt < POLL_TIMEOUT_MS) {
        await new Promise((resolve) => setTimeout(resolve, POLL_INTERVAL_MS));
        setElapsed(Date.now() - startAt);
        const st = await managedRequest("status").catch(() => null);
        if (st?.version === target) {
          setPhase("success");
          setStatusText("");
          return;
        }
      }
      setPhase("error");
      setStatusText("更新超时（超过 30 秒未完成），请稍后重试");
    } catch (err) {
      setPhase("error");
      setStatusText(err instanceof Error ? err.message : "更新失败，请稍后重试");
    } finally {
      pollingRef.current = false;
    }
  }, [check]);

  if (phase === "checking") {
    return (
      <Card size="small">
        <Flex align="center" gap={8}>
          <Spin size="small" />
          <Typography.Text type="secondary">正在检查更新…</Typography.Text>
        </Flex>
      </Card>
    );
  }

  const hasUpdate = check !== null && check.available && check.latest !== "";
  const showInstallGuide = !installed && installers.length > 0;

  if (!installed && !showInstallGuide) {
    // 未发布安装包且未安装一键更新版（或检查失败）时隐藏，不提供假链接
    return null;
  }

  const extensionPage =
    browser === "chrome"
      ? "chrome://extensions"
      : browser === "edge"
        ? "edge://extensions"
        : "浏览器的扩展管理页面";

  return (
    <Card size="small" title="云财插件更新">
      <Flex vertical gap={12}>
        {showInstallGuide && (
          <Alert
            type="info"
            showIcon
            message="尚未检测到已安装的云财更新助手"
            description={
              <Flex vertical gap={4}>
                <Typography.Text>首次使用请完成以下步骤。</Typography.Text>
                <Typography.Text>1. 下载下方对应系统的安装包并解压。</Typography.Text>
                <Typography.Text>
                  2. 运行解压目录中的安装助手（YunCai-Setup）：自动安装插件并配置浏览器；如弹出系统管理员授权窗口，请点「是」。
                </Typography.Text>
                <Typography.Text>
                  3. Windows：完全退出并重新打开 Chrome / Edge，插件会自动安装（无需开发者模式，也无需选择文件夹）；如曾手动加载过旧版云财插件，请在扩展管理页移除。
                </Typography.Text>
                <Typography.Text>
                  4. macOS / Linux 或公司电脑受策略限制时，打开 {extensionPage}，开启「开发者模式」，选择「加载已解压的扩展程序」并指向
                  extension 目录。
                </Typography.Text>
                <Typography.Text type="secondary">
                  仅在你点击更新后安装。请先完成正在进行的取数或申报操作。
                </Typography.Text>
              </Flex>
            }
          />
        )}

        {installed && phase !== "success" && (
          <Flex align="center" gap={8} wrap>
            <Typography.Text>当前版本：{check?.version || "未知"}</Typography.Text>
            {hasUpdate ? (
              <>
                <Tag color="blue">最新版本 {check?.latest}</Tag>
                <Button type="primary" disabled={phase === "updating"} onClick={() => void startUpdate()}>
                  立即更新
                </Button>
                {check?.browserManaged && (
                  <Typography.Text type="secondary">浏览器自动更新：重启浏览器后生效</Typography.Text>
                )}
              </>
            ) : (
              <Tag>已是最新版本</Tag>
            )}
          </Flex>
        )}

        {phase === "updating" && (
          <Flex vertical gap={4}>
            <Progress
              percent={Math.min(99, Math.round((elapsed / POLL_TIMEOUT_MS) * 100))}
              status="active"
            />
            <Typography.Text type="secondary">
              {statusText} 已等待 {Math.round(elapsed / 1000)} 秒
            </Typography.Text>
          </Flex>
        )}

        {phase === "success" && (
          <Alert
            type="success"
            showIcon
            message={browserManaged ? "新版本已发布" : "更新完成"}
            description={
              browserManaged
                ? `新版本 ${check?.latest || ""} 将由浏览器自动更新：请完全退出并重新打开 Chrome / Edge，然后刷新本页。`
                : "插件已更新到最新，请刷新浏览器页面后继续使用。"
            }
            action={
              <Button size="small" type="primary" onClick={() => window.location.reload()}>
                刷新页面
              </Button>
            }
          />
        )}

        {phase === "error" && installed && (
          <Alert
            type="error"
            showIcon
            message="更新未完成"
            description={statusText || "发生未知错误，请稍后重试。"}
            action={
              hasUpdate ? (
                <Button size="small" onClick={() => void startUpdate()}>
                  重试
                </Button>
              ) : undefined
            }
          />
        )}

        {installers.length > 0 && (
          <Flex vertical gap={4}>
            <Typography.Text strong>下载安装包</Typography.Text>
            <Flex gap={8} wrap>
              {installers.map((item) => {
                const current = item.os === detectInstallerOs();
                return (
                  <Button
                    key={item.file}
                    type={current ? "primary" : "default"}
                    href={item.url}
                    target="_blank"
                    rel="noreferrer"
                  >
                    下载 {item.label}
                    {current ? "（当前系统）" : ""}
                  </Button>
                );
              })}
            </Flex>
          </Flex>
        )}
      </Flex>
    </Card>
  );
}
