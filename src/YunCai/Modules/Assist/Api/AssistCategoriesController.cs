using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YunCai.Modules.Assist.Application;

namespace YunCai.Modules.Assist.Api
{
    /// <summary>
    /// 辅助核算类别管理接口：内置类别改名与列配置、自定义类别增删。
    /// 类别按账套隔离；内置类别不可删除，且现金流/部门/项目等专用报表仍绑定其固定编号。
    /// </summary>
    [ApiController]
    [Route("accountsets/{accountSetId:guid}/assist-categories")]
    [Authorize]
    public class AssistCategoriesController : ControllerBase
    {
        private readonly AssistCategoryService _service;

        public AssistCategoriesController(AssistCategoryService service) => _service = service;

        /// <summary>获取账套全部辅助核算类别（含列定义）。</summary>
        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<AssistCategoryDto>>> GetList(Guid accountSetId, CancellationToken cancellationToken)
            => Ok(await _service.GetListAsync(accountSetId, cancellationToken));

        /// <summary>新增自定义辅助核算类别。</summary>
        [HttpPost]
        public async Task<ActionResult<AssistCategoryDto>> Create(Guid accountSetId, [FromBody] CreateAssistCategoryRequest request, CancellationToken cancellationToken)
            => Ok(await _service.CreateCustomAsync(accountSetId, request, cancellationToken));

        /// <summary>修改类别名称；仅自定义类别可改层级规则。</summary>
        [HttpPut("{type:int}")]
        public async Task<IActionResult> Update(Guid accountSetId, int type, [FromBody] UpdateAssistCategoryRequest request, CancellationToken cancellationToken)
        {
            await _service.RenameAsync(accountSetId, type, request, cancellationToken);
            return NoContent();
        }

        /// <summary>删除自定义类别。</summary>
        [HttpDelete("{type:int}")]
        public async Task<IActionResult> Delete(Guid accountSetId, int type, CancellationToken cancellationToken)
        {
            await _service.DeleteAsync(accountSetId, type, cancellationToken);
            return NoContent();
        }

        /// <summary>整体保存类别的列配置（显隐、标题、顺序）。</summary>
        [HttpPut("{type:int}/columns")]
        public async Task<IActionResult> SaveColumns(Guid accountSetId, int type, [FromBody] SaveAssistColumnsRequest request, CancellationToken cancellationToken)
        {
            await _service.SaveColumnsAsync(accountSetId, type, request, cancellationToken);
            return NoContent();
        }
    }
}
