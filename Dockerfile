FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
ARG PROJECT
WORKDIR /work
COPY src ./src
RUN dotnet publish "src/$PROJECT/$PROJECT.csproj" -c Release -o /out /p:UseAppHost=false
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
ARG PROJECT
WORKDIR /app
COPY --from=build /out/ .
ENV MODULE_DLL=${PROJECT}.dll
RUN mkdir /data && chown app:app /data
USER app
ENTRYPOINT ["sh", "-c", "exec dotnet \"$MODULE_DLL\""]
