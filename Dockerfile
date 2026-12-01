# syntax=docker/dockerfile:1

# ---------- 前端构建 ----------
FROM node:24-alpine AS ui-build
WORKDIR /src/ui
COPY ui/package*.json ./
RUN npm ci
COPY ui/ ./
RUN npm run build

# ---------- 后端编译 ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api-build
WORKDIR /src
# 先只拷 csproj 做 restore，源码变更时能命中依赖层缓存
COPY src/YunCai/YunCai.csproj src/YunCai/
COPY src/YunCai.TaxGateway.Contracts/YunCai.TaxGateway.Contracts.csproj src/YunCai.TaxGateway.Contracts/
RUN dotnet restore src/YunCai/YunCai.csproj
COPY src/YunCai/ src/YunCai/
COPY src/YunCai.TaxGateway.Contracts/ src/YunCai.TaxGateway.Contracts/
RUN dotnet publish src/YunCai/YunCai.csproj -c Release -o /app/publish /p:UseAppHost=false

# ---------- 税局服务编译 ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS gateway-build
WORKDIR /src
COPY src/YunCai.TaxGateway/YunCai.TaxGateway.csproj src/YunCai.TaxGateway/
COPY src/YunCai.TaxGateway.Contracts/YunCai.TaxGateway.Contracts.csproj src/YunCai.TaxGateway.Contracts/
RUN dotnet restore src/YunCai.TaxGateway/YunCai.TaxGateway.csproj
COPY src/YunCai.TaxGateway/ src/YunCai.TaxGateway/
COPY src/YunCai.TaxGateway.Contracts/ src/YunCai.TaxGateway.Contracts/
RUN dotnet publish src/YunCai.TaxGateway/YunCai.TaxGateway.csproj -c Release -o /gateway/publish /p:UseAppHost=false

# ---------- 后端运行镜像（api 服务与一次性迁移任务共用）----------
# 智能报税的无头浏览器已拆到 tax-gateway，这里不再装 Chromium，镜像只剩运行时 + 主站程序。
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0
COPY --from=api-build /app/publish ./
EXPOSE 8080
ENTRYPOINT ["dotnet", "YunCai.dll"]

# ---------- 税局服务运行镜像（Playwright + Chromium，体积大头，且不随主站变更）----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS tax-gateway
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0 \
    PLAYWRIGHT_BROWSERS_PATH=/ms-playwright
COPY --from=gateway-build /gateway/publish ./
# 服务端登录电子税务局需要无头 Chromium；--with-deps 会一并装齐系统依赖。
RUN /app/.playwright/node/linux-x64/node /app/.playwright/package/cli.js install --with-deps chromium
EXPOSE 8080
ENTRYPOINT ["dotnet", "YunCai.TaxGateway.dll"]

# ---------- 前端站点镜像（nginx 托管 SPA 并反代 /api）----------
FROM nginx:1.27-alpine AS web
COPY ui/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=ui-build /src/ui/dist /usr/share/nginx/html
# 容器启动时按 YUNCAI_SHOW_OFFICIAL_SITE 环境变量生成 site.config.js，
# 让私有化部署无需改镜像/重新构建即可隐藏官方官网入口。nginx 官方 entrypoint
# 会自动执行 /docker-entrypoint.d/ 下的脚本。
COPY ui/docker-entrypoint.d/10-site-config.sh /docker-entrypoint.d/10-site-config.sh
RUN chmod +x /docker-entrypoint.d/10-site-config.sh
EXPOSE 80
