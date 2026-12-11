FROM mcr.microsoft.com/dotnet/runtime-deps:11.0.1-resolute-chiseled AS base
# hadolint ignore=DL3066
USER $APP_UID
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG BUILD_CONFIGURATION=Release

WORKDIR /build
COPY src src
COPY test test
COPY *.slnx .
COPY global.json .

RUN dotnet restore \
 && dotnet build
ARG TESTS_ENABLE=1
# hadolint ignore=SC1072,SC2288
RUN \[ ${TESTS_ENABLE} -ne 1 \] \
  || \
      ([ -d "test" \] \
      && dotnet test )

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN rm -rf test ./*slnx global.json \
  && dotnet publish "src/RedShirt.Example.JobWorker/RedShirt.Example.JobWorker.csproj" --self-contained -c $BUILD_CONFIGURATION -o /app/publish \
  && dotnet publish "src/RedShirt.Example.JobWorker.HealthCheck/RedShirt.Example.JobWorker.HealthCheck.csproj" --self-contained -c $BUILD_CONFIGURATION -o /app/publish

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["./RedShirt.Example.JobWorker"]
