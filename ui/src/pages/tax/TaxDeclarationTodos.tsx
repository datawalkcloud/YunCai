import { useRef, useState } from "react";
import { Alert, Button, Table } from "antd";
import { requestDeclarationCorrection, type DeclarationTodoRow } from "@/lib/plugin-bridge";

const columns = [
    { title: "事项名称", dataIndex: "name" },
    { title: "办理期限", dataIndex: "dueDate", width: 150 },
    { title: "税局状态", dataIndex: "status", width: 130 },
];

export function TaxDeclarationTodos({ taxpayerNumber, read, authorizeCorrection }: {
    taxpayerNumber: string;
    read: () => Promise<DeclarationTodoRow[]>;
    authorizeCorrection?: () => Promise<void>;
}) {
    const [rows, setRows] = useState<DeclarationTodoRow[] | null>(null);
    const [error, setError] = useState<string | null>(null);
    const [loading, setLoading] = useState(false);
    const [opening, setOpening] = useState(false);
    const inFlight = useRef(false);
    const configured = /^[0-9A-Z]{18}$/.test(taxpayerNumber);

    async function refresh() {
        if (!configured || inFlight.current) return;
        inFlight.current = true;
        setLoading(true);
        setError(null);
        setRows(null);
        try {
            setRows(await read());
        } catch (err) {
            setError(err instanceof Error ? err.message : "无法读取浙江电子税务局申报待办，请重试。");
        } finally {
            inFlight.current = false;
            setLoading(false);
        }
    }

    async function openCorrection(todo: DeclarationTodoRow) {
        if (!authorizeCorrection || inFlight.current) return;
        inFlight.current = true;
        setOpening(true);
        setError(null);
        try {
            await authorizeCorrection();
            await requestDeclarationCorrection(taxpayerNumber, { action: "open", todo });
        } catch (err) {
            setError(err instanceof Error ? err.message : "无法打开税局更正与作废清单。");
        } finally {
            inFlight.current = false;
            setOpening(false);
        }
    }

    return (
        <section className="mb-5 rounded-lg border border-(--border) p-4" aria-label="本期应申报">
            <div className="flex flex-wrap items-center justify-between gap-3">
                <div>
                    <h2 className="text-sm font-medium">浙江电子税务局 · 本期应申报</h2>
                    <p className="mt-1 text-[13px] text-(--muted-foreground)">
                        在当前浏览器登录税局后即可同步。待办所属征期由税局确定。
                    </p>
                </div>
                <Button loading={loading} disabled={!configured || opening} onClick={() => void refresh()}>同步申报待办</Button>
            </div>
            {!configured && <Alert className="mt-3" type="warning" title="请先在当前账套资料中维护 18 位纳税人识别号。" />}
            {error && <Alert className="mt-3" type="error" title={error} showIcon />}
            {rows && (
                <Table<DeclarationTodoRow>
                    className="mt-3"
                    columns={authorizeCorrection ? [...columns, {
                        title: "操作", key: "correction", width: 150,
                        render: (_, row: DeclarationTodoRow) => row.canCorrect ? (
                            <Button type="link" disabled={opening} onClick={() => void openCorrection(row)}>更正／作废</Button>
                        ) : "—",
                    }] : columns}
                    dataSource={rows}
                    rowKey={(row) => `${row.name}|${row.dueDate}|${row.status}`}
                    size="small"
                    pagination={false}
                    locale={{ emptyText: "税局首页暂无本期应申报事项" }}
                />
            )}
        </section>
    );
}
