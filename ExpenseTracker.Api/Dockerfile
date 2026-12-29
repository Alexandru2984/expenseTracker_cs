# ── Stage 1: Restore & publish ────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:11.0-alpine@sha256:92a0af16d2c12d44bcbac29e985153764654e7242a42f3627cb5e03aa0a71a73 AS build
WORKDIR /src

COPY ExpenseTracker.Api.csproj ./
RUN dotnet restore

COPY . ./
RUN dotnet publish -c Release -o /app/publish --no-restore

# ── Stage 2: Build EF migration bundle (self-contained, Alpine/musl) ─────────
FROM mcr.microsoft.com/dotnet/sdk:11.0-alpine@sha256:92a0af16d2c12d44bcbac29e985153764654e7242a42f3627cb5e03aa0a71a73 AS bundle
WORKDIR /src

COPY ExpenseTracker.Api.csproj ./
RUN dotnet restore

RUN dotnet tool install --global dotnet-ef --version 10.0.15
ENV PATH="$PATH:/root/.dotnet/tools"

COPY . ./
RUN dotnet ef migrations bundle \
    --self-contained -r linux-musl-x64 \
    -o /efbundle

# ── Stage 3: Runtime (Alpine, non-root) ───────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:11.0-alpine@sha256:2ed709f1f77e0d3fd033bbf28d8b183ad636e0fe7aae11eb6a58c78b5d5ea11c AS runtime
ARG VCS_REF=unknown
LABEL org.opencontainers.image.revision=$VCS_REF
LABEL org.expense-tracker.mfa-backup-check="1"
WORKDIR /app

RUN apk add --no-cache tzdata \
    && addgroup -g 101 -S appgroup && adduser -u 100 -S appuser -G appgroup
USER appuser

COPY --from=build --chown=appuser:appgroup /app/publish .
COPY --from=bundle --chown=appuser:appgroup /efbundle ./efbundle

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

ENTRYPOINT ["dotnet", "ExpenseTracker.Api.dll"]

