import dayjs from "dayjs";

export function TaxSyncStatus({ savedAt, message }: { savedAt?: string; message?: string | null }) {
    return (
        <p className="my-2 text-[13px] text-(--muted-foreground)" role="status">
            {savedAt && `数据同步于 ${dayjs(savedAt).format("YYYY-MM-DD HH:mm")}。`}
            {message}
        </p>
    );
}
