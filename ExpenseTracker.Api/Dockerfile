# ── Stage 1: Restore & publish ────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine@sha256:044eb0d119adb0b9f8a2a9ad039742d61aa70ff17a8e9d67648464250da0193e AS build
WORKDIR /src

COPY ExpenseTracker.Api.csproj ./
RUN dotnet restore

COPY . ./
RUN dotnet publish -c Release -o /app/publish --no-restore

# ── Stage 2: Build EF migration bundle (self-contained, Alpine/musl) ─────────
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine@sha256:044eb0d119adb0b9f8a2a9ad039742d61aa70ff17a8e9d67648464250da0193e AS bundle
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
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine@sha256:9dd98219c969bce690111b002347724bbcb903c4604ec3bd09b452ed640b816a AS runtime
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

