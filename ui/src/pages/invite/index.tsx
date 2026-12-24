import { useCallback, useEffect, useRef, useState } from "react";
import { useNavigate, useParams } from "react-router";
import { InvitationsApi } from "@/apis-gen";
import { apiConfig, apiErrorMessage } from "@/lib/api-client";
import { useAuth } from "@/auth/AuthContext";

/**
 * 被邀请人接受邀请页。RequireAuth 保证已登录（未登录会跳登录并带 state.from 回来，
 * 手机号验证码首登会自动建号；若尚未设密码则先引导设密）。进入后按令牌接受邀请，
 * 成功后进入应用（默认账套即刚被加入的账套）。
 */
export default function InviteAcceptPage() {
    const { token: inviteToken } = useParams<{ token: string }>();
    const { token } = useAuth();
    const navigate = useNavigate();
    const [status, setStatus] = useState<"working" | "done" | "error">("working");
    const [message, setMessage] = useState("正在接受邀请…");
    const ran = useRef(false);

    const accept = useCallback(async () => {
        if (!token || !inviteToken) return;
        try {
            await new InvitationsApi(apiConfig(token)).invitationsAcceptPost({ acceptInvitationRequest: { token: inviteToken } });
            setStatus("done");
            setMessage("已成功加入账套，正在进入…");
            setTimeout(() => navigate("/app", { replace: true }), 600);
        } catch (err) {
            setStatus("error");
            setMessage(await apiErrorMessage(err, "接受邀请失败，请确认使用被邀请手机号登录后重试。"));
        }
    }, [token, inviteToken, navigate]);

    useEffect(() => {
        if (ran.current) return;
        ran.current = true;
        void accept();
    }, [accept]);

    return (
        <div className="flex min-h-svh items-center justify-center bg-(--background) px-4">
            <div className="w-full max-w-[420px] rounded-2xl border border-(--border) bg-(--card) p-8 text-center">
                <div className="mb-4 text-[18px] font-medium text-(--foreground)">接受账套邀请</div>
                <p className={`text-[14px] ${status === "error" ? "text-(--danger)" : "text-(--muted-foreground)"}`}>{message}</p>
                {status === "error" && (
                    <div className="mt-6 flex items-center justify-center gap-3">
                        <button className="rounded-md border border-(--border) px-4 py-2 text-[13px]" onClick={() => navigate("/login", { replace: true })}>
                            去登录
                        </button>
                        <button className="rounded-md bg-(--brand) px-4 py-2 text-[13px] text-white" onClick={() => void accept()}>
                            重试
                        </button>
                    </div>
                )}
            </div>
        </div>
    );
}
