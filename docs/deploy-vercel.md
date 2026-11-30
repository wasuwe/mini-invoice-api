# Free demo on Vercel

Live demo: **https://mini-invoice-api.vercel.app** (web UI) and **/swagger** (API). Both run in demo mode, described below.

There are three ways to run it:

| | **A. Demo mode + Neon Postgres** (what the live demo uses) | **A0. Demo mode, SQLite** | **B. Real databases** |
| --- | --- | --- | --- |
| Data | One shared Postgres database (Neon free plan via the Vercel Marketplace). Audit entries are kept in its outbox table. Sample data is loaded once. | A SQLite file inside each instance | Azure SQL Database (free offer) and MongoDB Atlas (free) |
| External accounts | Vercel only (Neon is installed from the Marketplace) | None | Azure and Atlas |
| Consistency | **Every instance sees the same data** | **Each instance has its own data.** Vercel starts more instances under concurrent load, so records "disappear". Use it only for local or single-instance runs. | Shared |

All three apply the same business rules, and `DemoModeTests` runs on both SQLite and Postgres. Numbering, idempotency, retries and concurrency are covered.

## A. Demo mode on Neon Postgres

1. Install Neon from the Marketplace: https://vercel.com/marketplace/neon. Choose the **Free** plan and a region, and connect it to the project. The live demo uses **US East (aws-us-east-1)**; keep the API in the same region (see the note under B). This sets `DATABASE_URL` (pooled) and `DATABASE_URL_UNPOOLED` (direct).
2. Set these production environment variables:

   | Name | Value |
   | --- | --- |
   | `PORT` | `8080` |
   | `DemoMode__Enabled` | `true` |
   | `Swagger__Enabled` | `true` |

3. Run `vercel deploy --prod`. On start, the API reads `DATABASE_URL`, takes a Postgres advisory lock over the unpooled connection, creates the schema from the model and loads the Thai sample data. Instances that start at the same moment wait on the lock, then find the work done.

How the Postgres demo keeps the same guarantees:
- **Numbering:** `INSERT ... ON CONFLICT DO UPDATE ... RETURNING` locks the counter row until the transaction ends.
- **Concurrent edits:** `xmin` replaces `rowversion`, so a concurrent edit fails with 409 instead of overwriting.
- **Retries:** transient errors are retried, for example while Neon wakes from scale-to-zero.

Schema changes are not migrated on Postgres, because the schema is built from the model (`EnsureCreated`). After a model change, drop the demo database's tables, for example by resetting the Neon branch, and redeploy.

## A0. Demo mode on SQLite (local only)

Without `DATABASE_URL`, demo mode falls back to a SQLite file per instance:
`docker run -p 8080:8080 -e DemoMode__Enabled=true -e Swagger__Enabled=true <image built from Dockerfile.vercel>`.

## B. Real databases


Runs the API on Vercel's free **Hobby** plan as a container function, with free databases:

| Part | Service (free tier) | Limits that matter for a demo |
| --- | --- | --- |
| API | Vercel Hobby, built from `Dockerfile.vercel` | Personal, non-commercial use only. Scales to zero after 5 min idle. |
| SQL Server | [Azure SQL Database free offer](https://learn.microsoft.com/azure/azure-sql/database/free-offer) | 100,000 vCore-seconds + 32 GB per month; auto-pauses when idle |
| MongoDB | [MongoDB Atlas Free cluster](https://www.mongodb.com/docs/atlas/reference/free-shared-limitations/) | 512 MB, no backups; idle clusters may be removed |

> **Expect a slow first request.** After a quiet period, both the Vercel container and Azure SQL are asleep. The first request wakes both and can take 10–60 seconds; EF Core retries while Azure SQL resumes. Requests after that are fast.

> **Demo only.** The database firewalls below are open to all IPs, because Vercel's and GitHub's outbound IPs change. Use long random passwords, and don't put real customer data here.

Keep the API in the same region as the database: every page makes several queries, so a cross-ocean database adds a lot of latency per page. The live demo's Neon database is in us-east-1, so `vercel.json` pins the API to `iad1`. If you create Neon in Singapore instead, set `"regions": ["sin1"]`.

## 1. Azure SQL Database (free)

1. In the Azure portal, create an **SQL database**. On the first screen, click **Apply offer** for the free offer.
2. Create a new server. Use **SQL authentication** with an admin login and a long random password, and set the location to **Southeast Asia**.
3. Under **Behavior when free limit reached**, choose **Auto-pause the database until next month**. With this setting it can never cost money.
4. Under **Networking**, choose public endpoint and add a firewall rule from `0.0.0.0` to `255.255.255.255`.
5. Copy the ADO.NET connection string from **Connection strings** and fill in the password. Raise the timeout so a resume has time to finish:
   ```
   Server=tcp:<server>.database.windows.net,1433;Initial Catalog=<db>;User ID=<admin>;Password=<password>;Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;
   ```

## 2. MongoDB Atlas (free)

1. Create a **Free** cluster on AWS **Singapore (ap-southeast-1)**.
2. Under **Database Access**, add a user with a long random password.
3. Under **Network Access**, add `0.0.0.0/0`.
4. Copy the `mongodb+srv://...` connection string from **Connect → Drivers**.

## 3. Create the schema and sample data

Pick one of these:

- **GitHub Actions.** Add the repository secrets `DEMO_SQL_CONNECTION_STRING` and `DEMO_MONGO_CONNECTION_STRING`, then run **Prepare demo database** from the Actions tab.
- **From this machine, with Docker.**
  ```bash
  docker build -f Dockerfile.vercel -t mini-invoice-vercel .
  docker run --rm \
    -e ConnectionStrings__SqlServer='<azure sql connection string>' \
    -e Mongo__ConnectionString='<atlas connection string>' \
    -e Mongo__Database=mini_invoice \
    mini-invoice-vercel --migrate --seed
  ```

Both run `--migrate --seed`, which applies the EF Core migrations, creates the Mongo audit index, loads the sample data (only if the database is empty) and exits. Run it again whenever a new migration is merged. The web container does not migrate on start.

## 4. Deploy to Vercel

1. Import the GitHub repository in the Vercel dashboard (**Add New → Project**), or run `vercel` in the repository root. Vercel finds `Dockerfile.vercel` and builds the image. `.vercelignore` keeps tests and infra out of the upload.
2. In **Settings → Environment Variables (Production)**, add:

   | Name | Value |
   | --- | --- |
   | `PORT` | `8080` (required: the image runs as non-root and cannot listen on 80) |
   | `ConnectionStrings__SqlServer` | Azure SQL connection string |
   | `Mongo__ConnectionString` | Atlas connection string |
   | `Mongo__Database` | `mini_invoice` |
   | `Swagger__Enabled` | `true`, so visitors can try the API at `/swagger` |

3. Deploy to production: push to the production branch, or run `vercel deploy --prod`.
4. Open `https://<project>.vercel.app/health/ready`. The first call may be slow (see above). Then try `/swagger`, or set `@baseUrl` in `src/MiniInvoice.Api/MiniInvoice.Api.http` to the Vercel URL.

## Notes from the first real deploy

- **The first deployment of a new project goes to production.** Even a plain `vercel deploy` (without `--prod`) is aliased to `https://<project>.vercel.app`. Set the environment variables before the first deploy.
- **URLs of individual deployments are behind Vercel Authentication** (they return 302 to a login page). The production alias `<project>.vercel.app` is public. To test a protected URL from a terminal, use `vercel curl <path> --deployment <url>`.
- **The app refuses to start if `ConnectionStrings__SqlServer` or `Mongo__ConnectionString` is missing**, and the runtime logs (`vercel logs <url>`) say which one.
- **`vercel link` may fail to connect the GitHub repository** if the Vercel GitHub App has no access to it. CLI deploys still work. To deploy on every push, grant the app access, then run `vercel git connect`.

## Costs to watch

- Vercel Container Registry stores the image at $0.10/GB. The image is about 100–200 MB; check the Hobby allowance on the [limits page](https://vercel.com/docs/container-registry/limits-and-pricing).
- Azure SQL cannot charge you as long as step 1.3 is set to auto-pause. Track the **Free amount remaining** metric to see how much of the month's allowance is left.
- Atlas Free has no paid overage; it throttles instead.
