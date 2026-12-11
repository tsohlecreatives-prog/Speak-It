# Production image. Build context: repository root. One container serves the Vue app and the API from one origin
# (settled decision 1). The runtime is the chiselled "-extra" image (settled decision 2): no shell or package manager,
# runs as a non-root user, and includes ICU and tzdata for culture formatting and time zones.
# docker compose uses backend/src/Host/EnglishSchool.Api/Dockerfile.dev for local development instead.

# 1. Front end: install exactly the locked packages, then build.
FROM node:26-alpine AS web
WORKDIR /web
# Corepack is no longer bundled with Node 25+, so install the pinned pnpm directly.
RUN npm install --global pnpm@10.6.2
COPY frontend/web/package.json frontend/web/pnpm-lock.yaml ./
RUN pnpm install --frozen-lockfile
COPY frontend/web/ ./
RUN pnpm build

# 2. Back end: restore, add the built front end to wwwroot, publish.
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src

# Restore first, so package downloads are cached while only source files change.
COPY backend/Directory.Build.props backend/Directory.Packages.props backend/
COPY backend/src/BuildingBlocks/EnglishSchool.SharedKernel/EnglishSchool.SharedKernel.csproj backend/src/BuildingBlocks/EnglishSchool.SharedKernel/
COPY backend/src/Modules/Identity/EnglishSchool.Modules.Identity/EnglishSchool.Modules.Identity.csproj backend/src/Modules/Identity/EnglishSchool.Modules.Identity/
COPY backend/src/Modules/Identity/EnglishSchool.Modules.Identity.Contracts/EnglishSchool.Modules.Identity.Contracts.csproj backend/src/Modules/Identity/EnglishSchool.Modules.Identity.Contracts/
COPY backend/src/Modules/Catalogue/EnglishSchool.Modules.Catalogue/EnglishSchool.Modules.Catalogue.csproj backend/src/Modules/Catalogue/EnglishSchool.Modules.Catalogue/
COPY backend/src/Modules/Catalogue/EnglishSchool.Modules.Catalogue.Contracts/EnglishSchool.Modules.Catalogue.Contracts.csproj backend/src/Modules/Catalogue/EnglishSchool.Modules.Catalogue.Contracts/
COPY backend/src/Modules/Media/EnglishSchool.Modules.Media/EnglishSchool.Modules.Media.csproj backend/src/Modules/Media/EnglishSchool.Modules.Media/
COPY backend/src/Modules/Media/EnglishSchool.Modules.Media.Contracts/EnglishSchool.Modules.Media.Contracts.csproj backend/src/Modules/Media/EnglishSchool.Modules.Media.Contracts/
COPY backend/src/Modules/Enrolment/EnglishSchool.Modules.Enrolment/EnglishSchool.Modules.Enrolment.csproj backend/src/Modules/Enrolment/EnglishSchool.Modules.Enrolment/
COPY backend/src/Modules/Enrolment/EnglishSchool.Modules.Enrolment.Contracts/EnglishSchool.Modules.Enrolment.Contracts.csproj backend/src/Modules/Enrolment/EnglishSchool.Modules.Enrolment.Contracts/
COPY backend/src/Modules/Learning/EnglishSchool.Modules.Learning/EnglishSchool.Modules.Learning.csproj backend/src/Modules/Learning/EnglishSchool.Modules.Learning/
COPY backend/src/Modules/Learning/EnglishSchool.Modules.Learning.Contracts/EnglishSchool.Modules.Learning.Contracts.csproj backend/src/Modules/Learning/EnglishSchool.Modules.Learning.Contracts/
COPY backend/src/Modules/Notifications/EnglishSchool.Modules.Notifications/EnglishSchool.Modules.Notifications.csproj backend/src/Modules/Notifications/EnglishSchool.Modules.Notifications/
COPY backend/src/Modules/Notifications/EnglishSchool.Modules.Notifications.Contracts/EnglishSchool.Modules.Notifications.Contracts.csproj backend/src/Modules/Notifications/EnglishSchool.Modules.Notifications.Contracts/
COPY backend/src/Host/EnglishSchool.Api/EnglishSchool.Api.csproj backend/src/Host/EnglishSchool.Api/
RUN dotnet restore backend/src/Host/EnglishSchool.Api/EnglishSchool.Api.csproj

COPY .editorconfig .
COPY backend/src backend/src
COPY --from=web /web/dist backend/src/Host/EnglishSchool.Api/wwwroot
RUN dotnet publish backend/src/Host/EnglishSchool.Api/EnglishSchool.Api.csproj -c Release -o /app --no-restore

# 3. Runtime: chiselled, non-root, with ICU and time-zone data.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    ASPNETCORE_HTTP_PORTS=8080
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
ENTRYPOINT ["dotnet", "EnglishSchool.Api.dll"]
