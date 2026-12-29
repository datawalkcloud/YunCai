using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 组合根接线闸门：所有 MVC 控制器的构造函数依赖必须能从 DI 容器解析。
/// 漏注册（如 AssetV2AcquisitionService / AssetCardAttachmentService 只进了控制器没进 Program.cs）
/// 编译期不报错，而是该控制器的每个请求运行时 500「Unable to resolve service」。
/// </summary>
public sealed class DependencyInjectionWiringTests : IDisposable
{
    private readonly ApiTestFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public void Every_controller_dependency_is_registered()
    {
        var controllers = typeof(Program).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t))
            .ToList();
        Assert.NotEmpty(controllers);

        using var scope = _factory.Services.CreateScope();
        var missing = new List<string>();
        foreach (var controller in controllers)
        {
            foreach (var ctor in controller.GetConstructors())
            {
                foreach (var parameter in ctor.GetParameters())
                {
                    if (parameter.HasDefaultValue) continue;
                    if (scope.ServiceProvider.GetService(parameter.ParameterType) is null)
                    {
                        missing.Add($"{controller.Name} -> {parameter.ParameterType.Name}");
                    }
                }
            }
        }

        Assert.True(missing.Count == 0, "控制器依赖未在 DI 注册：" + string.Join("；", missing.Distinct()));
    }

    /// <summary>
    /// 不只控制器：所有按实现类型注册的服务，其构造函数依赖也必须在容器里可解析，
    /// 否则只在首次解析该服务时才 500（例如被新控制器间接依赖的场景）。
    /// </summary>
    [Fact]
    public void Every_registered_implementation_dependency_is_registered()
    {
        // 先触发宿主构建，ConfigureTestServices 才会把真实注册表交出来。
        using var scope = _factory.Services.CreateScope();
        var services = _factory.ServiceRegistrations;
        Assert.NotNull(services);
        var missing = new List<string>();
        foreach (var descriptor in services!.Where(d => d.ImplementationType is not null))
        {
            var implementation = descriptor.ImplementationType!;
            if (implementation.Assembly != typeof(Program).Assembly) continue;

            var candidates = implementation.GetConstructors()
                .OrderByDescending(c => c.GetParameters().Length)
                .ToList();
            var resolved = candidates.FirstOrDefault(ctor => ctor.GetParameters()
                .All(p => p.HasDefaultValue || Resolvable(scope.ServiceProvider, services, p.ParameterType)));
            if (resolved is null)
            {
                var first = candidates.FirstOrDefault();
                if (first is null) continue;
                foreach (var p in first.GetParameters().Where(p => !p.HasDefaultValue
                             && !Resolvable(scope.ServiceProvider, services, p.ParameterType)))
                {
                    missing.Add($"{implementation.Name} -> {p.ParameterType.Name}");
                }
            }
        }

        Assert.True(missing.Count == 0, "已注册服务的依赖未在 DI 注册：" + string.Join("；", missing.Distinct()));
    }

    private static bool Resolvable(IServiceProvider provider, IServiceCollection services, Type type)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)) return true;
        if (services.Any(d => d.ServiceType == type)) return true;
        var isService = provider.GetService<IServiceProviderIsService>();
        return isService?.IsService(type) == true;
    }
}
