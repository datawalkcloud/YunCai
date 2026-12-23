import { useCallback, useEffect, useRef, useState } from "react";
import { useAuth } from "@/auth/AuthContext";
import { recognizeFile } from "./parsers";
import { validateDraft, draftToConfirmItem } from "./validation";
import { LIMITS } from "./limits";
import { checkInvoiceNos, confirmInvoices, type InvoiceDirection } from "./api";
import type { InvoiceDraft, StatusItem, BatchSummary } from "./types";

export interface UseRecognitionOptions {
  accountSetId: string;
  direction: InvoiceDirection;
  onComplete?: (result: { created: number; duplicate: number; failed: number }) => void;
}

export function useInvoiceRecognition({ accountSetId, direction, onComplete }: UseRecognitionOptions) {
  const { token } = useAuth();
  const [items, setItems] = useState<StatusItem[]>([]);
  const [summary, setSummary] = useState<BatchSummary>({
    totalFiles: 0, totalInvoices: 0, ready: 0, needsReview: 0, duplicate: 0, failed: 0,
  });
  const [processing, setProcessing] = useState(false);
  const abortRef = useRef<AbortController | null>(null);
  const taskVersionRef = useRef(0);

  const updateSummary = useCallback((list: StatusItem[]) => {
    const files = new Set(list.map((x) => x.draft.sourceFile));
    setSummary({
      totalFiles: files.size,
      totalInvoices: list.length,
      ready: list.filter((x) => x.status === "ready").length,
      needsReview: list.filter((x) => x.status === "needs-review").length,
      duplicate: list.filter((x) => x.status === "duplicate").length,
      failed: list.filter((x) => x.status === "failed").length,
    });
  }, []);

  /** 解析一批文件，不提交。 */
  const parseFiles = useCallback(
    async (files: File[]) => {
      const version = ++taskVersionRef.current;
      const controller = new AbortController();
      abortRef.current?.abort();
      abortRef.current = controller;

      setProcessing(true);
      const results: StatusItem[] = [];

      for (let i = 0; i < files.length; i += LIMITS.maxConcurrentParses) {
        if (version !== taskVersionRef.current || controller.signal.aborted) break;

        const chunk = files.slice(i, i + LIMITS.maxConcurrentParses);
        const parsed = await Promise.allSettled(
          chunk.map(async (file) => {
            if (file.size > LIMITS.maxSingleFileSize) {
              return [{
                clientId: `overflow-${file.name}`,
                format: "xml" as const,
                sourceFile: file.name,
                invoiceType: "",
                invoiceCode: null,
                invoiceNo: "",
                issueDate: "",
                inputDate: new Date().toISOString().slice(0, 10),
                buyer: { name: "", taxNo: null },
                seller: { name: "", taxNo: null },
                totals: { amount: "", taxAmount: "", withTax: "" },
                lines: [],
                issues: [{ code: "RESOURCE_EXCEEDED" as const, message: `文件 ${file.name} 超过 20 MiB 限制。` }],
                confirmations: new Set<"missingTaxNo" | "taxRounding">(),
                editedFields: new Set<string>(),
                remark: null,
                bizType: null,
              } satisfies InvoiceDraft];
            }

            if (version !== taskVersionRef.current) return [];
            const drafts = await recognizeFile(file);
            return drafts;
          }),
        );

        for (const p of parsed) {
          if (version !== taskVersionRef.current) break;
          if (p.status === "rejected") continue;

          for (const draft of p.value) {
            const validation = validateDraft(draft);
            results.push({
              draft: { ...draft, issues: [...draft.issues, ...validation.issues.filter((vi) => !draft.issues.some((di) => di.field === vi.field && di.code === vi.code))] },
              // 零问题即「可导入」；有待确认或已确认项才进「待确认」，不得把校验通过的票压成待确认。
              status: validation.issues.length === 0 ? "ready" : "needs-review",
              serverIssues: [],
              invoiceId: null,
            });
          }
        }
      }

      if (version !== taskVersionRef.current) return;
      setItems(results);
      updateSummary(results);
      setProcessing(false);

      const readyNos = results
        .filter((x) => x.status === "ready" || x.status === "needs-review")
        .map((x) => x.draft.invoiceNo);

      if (readyNos.length > 0) {
        await runDuplicateCheck(results, version, controller.signal);
      }
    },
    [accountSetId, direction, updateSummary, token],
  );

  /** 查重：将 ready 票标记为 duplicate。 */
  const runDuplicateCheck = useCallback(
    async (list: StatusItem[], version: number, signal: AbortSignal) => {
      const submittable = list.filter((x) => x.status === "ready" || x.status === "needs-review");
      const nos = submittable.map((x) => x.draft.invoiceNo);

      for (let i = 0; i < nos.length; i += LIMITS.maxCheckBatch) {
        if (version !== taskVersionRef.current || signal.aborted) return;
        const batch = nos.slice(i, i + LIMITS.maxCheckBatch);
        try {
          const res = await checkInvoiceNos(accountSetId, { direction, invoiceNos: batch }, signal, token);
          const dupSet = new Set(res.existingInvoiceNos);
          setItems((prev) => {
            const updated = prev.map((x) =>
              dupSet.has(x.draft.invoiceNo) && x.status !== "failed"
                ? { ...x, status: "duplicate" as const }
                : x,
            );
            updateSummary(updated);
            return updated;
          });
        } catch {
          // 查重失败不阻断流程，提交时服务端再校验
        }
      }
    },
    [accountSetId, direction, updateSummary, token],
  );

  /** 提交选中的发票。 */
  const submitSelected = useCallback(
    async (clientIds: Set<string>) => {
      const selected = items.filter(
        (x) => clientIds.has(x.draft.clientId) && x.status !== "duplicate" && x.status !== "failed",
      );
      // 提交硬闸门：有票号、有明细，且本地校验通过（未确认的待确认票不得随批提交，防止把已知错误塞给后端）。
      const submittable = selected.filter(
        (x) => x.draft.invoiceNo && x.draft.lines.length > 0 && validateDraft(x.draft).submittable,
      );
      if (submittable.length === 0) return;

      const version = ++taskVersionRef.current;
      const controller = new AbortController();
      const submittableIds = new Set(submittable.map((x) => x.draft.clientId));

      setItems((prev) =>
        prev.map((x) =>
          submittableIds.has(x.draft.clientId) ? { ...x, status: "submitting" as const } : x,
        ),
      );

      const chunks: StatusItem[][] = [];
      for (let i = 0; i < submittable.length; i += LIMITS.maxConfirmBatch) {
        chunks.push(submittable.slice(i, i + LIMITS.maxConfirmBatch));
      }

      let created = 0;
      let duplicate = 0;
      let failed = 0;

      for (const chunk of chunks) {
        if (version !== taskVersionRef.current || controller.signal.aborted) break;

        const confirmItems = chunk.map((x) => draftToConfirmItem(x.draft));

        try {
          const res = await confirmInvoices(
            accountSetId,
            { direction, items: confirmItems },
            controller.signal,
            token,
          );

          const resultMap = new Map(res.results.map((r) => [r.clientId, r]));

          setItems((prev) => {
            const updated = prev.map((x) => {
              const r = resultMap.get(x.draft.clientId);
              if (!r) return x;
              if (r.status === "created") {
                created++;
                return { ...x, status: "submitted" as const, invoiceId: r.invoiceId, serverIssues: [] };
              }
              if (r.status === "duplicate") {
                duplicate++;
                return { ...x, status: "duplicate" as const, serverIssues: r.issues };
              }
              if (r.issues.length > 0 && r.issues.every((i) => i.code === "CONFIRMATION_REQUIRED")) {
                // 纯确认类拒绝（账套无税号等）：退回「待确认」，校对编辑器勾选确认后可重新提交，不得判死为失败。
                return { ...x, status: "needs-review" as const, serverIssues: r.issues };
              }
              failed++;
              return { ...x, status: "failed" as const, serverIssues: r.issues };
            });
            updateSummary(updated);
            return updated;
          });
        } catch (err) {
          setItems((prev) => {
            const updated = prev.map((i) => {
              if (!submittableIds.has(i.draft.clientId) || i.status !== "submitting") return i;
              failed++;
              return {
                ...i,
                status: "failed" as const,
                serverIssues: [{ code: "NETWORK", field: null, message: err instanceof Error ? err.message : "网络异常，提交结果未知：请先刷新列表核实是否已导入，再决定是否重试，避免重复入库。" }],
              };
            });
            updateSummary(updated);
            return updated;
          });
        }
      }

      onComplete?.({ created, duplicate, failed });
    },
    [items, accountSetId, direction, updateSummary, onComplete, token],
  );

  /** 更新单张草稿（用户在预览中编辑）。 */
  const updateDraft = useCallback((clientId: string, patch: Partial<InvoiceDraft>) => {
    setItems((prev) => {
      const updated = prev.map((x) => {
        if (x.draft.clientId !== clientId) return x;
        const draft = { ...x.draft, ...patch };
        const v = validateDraft(draft);
        return { ...x, draft, status: v.submittable ? "ready" as const : "needs-review" as const };
      });
      updateSummary(updated);
      return updated;
    });
  }, [updateSummary]);

  /** 添加或移除确认。 */
  const toggleConfirmation = useCallback((clientId: string, key: "missingTaxNo" | "taxRounding") => {
    setItems((prev) => {
      const updated = prev.map((x) => {
        if (x.draft.clientId !== clientId) return x;
        const conf = new Set(x.draft.confirmations);
        if (conf.has(key)) conf.delete(key);
        else conf.add(key);
        const draft = { ...x.draft, confirmations: conf };
        const v = validateDraft(draft);
        return { ...x, draft, status: v.submittable ? "ready" as const : "needs-review" as const };
      });
      updateSummary(updated);
      return updated;
    });
  }, [updateSummary]);

  /** 移除单张。 */
  const removeItem = useCallback((clientId: string) => {
    setItems((prev) => {
      const updated = prev.filter((x) => x.draft.clientId !== clientId);
      updateSummary(updated);
      return updated;
    });
  }, [updateSummary]);

  /** 重置全部。 */
  const reset = useCallback(() => {
    abortRef.current?.abort();
    taskVersionRef.current++;
    setItems([]);
    setSummary({ totalFiles: 0, totalInvoices: 0, ready: 0, needsReview: 0, duplicate: 0, failed: 0 });
    setProcessing(false);
  }, []);

  useEffect(() => {
    return () => {
      abortRef.current?.abort();
    };
  }, []);

  return {
    items,
    summary,
    processing,
    parseFiles,
    submitSelected,
    updateDraft,
    toggleConfirmation,
    removeItem,
    reset,
  };
}
