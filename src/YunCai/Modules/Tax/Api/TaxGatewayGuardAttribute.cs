using YunCai.Modules.Tax.Application;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace YunCai.Modules.Tax.Api
{
    /// <summary>
    /// 税局通道的前置闸门：私有化部署可以完全不起 tax-gateway 容器（compose 里是可选 profile），
    /// 这时需要浏览器的税局接口统一回一句中文说明，而不是让转发层把异常抛到管道里变成 500。
    /// 纯本地取数的端点（任务台账、个税报表、任务轮询）不受影响，用 <see cref="TaxGatewayOptionalAttribute"/> 豁免。
    /// 后台任务不经过这里，失败信息按原样记进任务中心。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    internal sealed class TaxGatewayGuardAttribute : TypeFilterAttribute
    {
        public TaxGatewayGuardAttribute() : base(typeof(Guard))
        {
        }

        private sealed class Guard : IActionFilter
        {
            private readonly TaxPortalService _portal;

            public Guard(TaxPortalService portal)
            {
                _portal = portal;
            }

            public void OnActionExecuting(ActionExecutingContext context)
            {
                if (_portal.IsConfigured
                    || context.ActionDescriptor.EndpointMetadata.OfType<TaxGatewayOptionalAttribute>().Any())
                {
                    return;
                }

                context.Result = new BadRequestObjectResult(new { message = TaxPortalService.NotConfiguredMessage });
            }

            public void OnActionExecuted(ActionExecutedContext context)
            {
            }
        }
    }

    /// <summary>标记不依赖税局浏览器服务的端点，未启用智能报税时照常可用。</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class TaxGatewayOptionalAttribute : Attribute
    {
    }
}
