---
name: verify
description: Run the SKERPAPI main API and the RBAC admin site locally against a throwaway database and drive them end to end.
---

# Verify SKERPAPI at runtime

Never use the `SKERPAPI` database for verification. `OUT` below is a folder outside the repo.

## Setup

```powershell
pwsh ./scripts/init-rbac-db.ps1 -Database SKERPAPI_Verify
dotnet publish src/SKERPAPI.Admin/SKERPAPI.Admin.Web -c Release -o OUT\admin
dotnet build src/SKERPAPI.Host -c Debug -o OUT\site\bin
```

Copy `src/SKERPAPI.Host/Web.config` and `Global.asax` to `OUT\site`, then point `RbacDb` at `SKERPAPI_Verify`.

- Admin: set `ConnectionStrings__RbacAdmin`, `Admin__AdminGroup` and `Admin__MainWebConfigPath`, then run
  `dotnet SKERPAPI.Admin.Web.dll --urls http://localhost:5191` from `OUT\admin`.
  Group `S-1-5-32-545` (Users) lets you in. `S-1-5-32-546` (Guests) gives 403.
- API: `iisexpress.exe /path:OUT\site /port:5195 /systray:false`. Debug build is needed for `/api/token` over HTTP.

## Drive

- The Browser pane signs in to the admin site automatically. In PowerShell use
  `-UseDefaultCredentials -AllowUnencryptedAuthentication`. `curl --negotiate -u :` fails with SEC_E_NO_CREDENTIALS.
- Admin POSTs need `__RequestVerificationToken` from the same session.
- Worth driving: create client, issue key, assign role, call the API with that key, revoke it, remove the role.

## Gotchas

- Role and permission changes take up to 60 s to reach the API. Use a fresh client to skip the wait.
- The 100-request limit is shared by every caller of a module, so earlier calls skew later ones. It clears after 60 s idle.
- 20 failed logins in 60 s block the IP. Test this on a separate site instance.
- API logs go to `App_Data\logs` under the directory that started IIS Express, not under the site.

## Clean up

Stop the processes, drop `SKERPAPI_Verify`, and remove the log file the run created.
