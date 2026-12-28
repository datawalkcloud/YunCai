using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.FixedAssets.Api
{
    /// <summary>
    /// 已启用资产 v2 账簿的账套，禁止再经旧资产控制器写入（尤其旧的直接清理、批量删除、
    /// 旧计提与覆盖式导入），统一返回 409 并给出升级入口；旧账套与只读请求保持原行为。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class LegacyAssetWriteGuardAttribute : Attribute, IAsyncActionFilter
    {
        private static readonly HashSet<string> WriteMethods = new(StringComparer.OrdinalIgnoreCase)
        {
            HttpMethods.Post, HttpMethods.Put, HttpMethods.Patch, HttpMethods.Delete,
        };

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var request = context.HttpContext.Request;
            if (!WriteMethods.Contains(request.Method) || request.Path.Value?.EndsWith("/labels/pdf", StringComparison.OrdinalIgnoreCase) == true)
            {
                await next();
                return;
            }

            if (!Guid.TryParse(context.RouteData.Values["accountSetId"]?.ToString(), out var accountSetId))
            {
                await next();
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var activeBook = await db.FaBooks.AsNoTracking()
                .AnyAsync(b => b.AccountSetId == accountSetId && b.State == FaBookState.Active,
                    context.HttpContext.RequestAborted);
            if (!activeBook)
            {
                await next();
                return;
            }

            context.Result = new ObjectResult(new ProblemDetails
            {
                Title = "该账套已启用资产重构 v2，旧写入接口已停用，请通过资产月末工作台、单据中心与凭证中心办理。",
                Status = StatusCodes.Status409Conflict,
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.10",
                Extensions =
                {
                    ["code"] = "ASSET_LEGACY_WRITE_BLOCKED",
                    ["upgrade"] = $"/accountsets/{accountSetId}/assets/workbench",
                },
            })
            {
                StatusCode = StatusCodes.Status409Conflict,
                ContentTypes = ["application/problem+json"],
            };
        }
    }
}
