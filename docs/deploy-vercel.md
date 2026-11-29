# Free demo on Vercel

Live demo: **https://mini-invoice-api.vercel.app** (web UI) and **/swagger** (API). Both run in demo mode, described below.

There are two ways to run it:

| | **A. Demo mode** (what the live demo uses) | **B. Real databases** |
| --- | --- | --- |
| Data | SQLite inside the container, plus an in-memory audit log. Sample data is created on every start. | Azure SQL Database (free offer) and MongoDB Atlas (free) |
| External accounts | None besides Vercel | Azure and Atlas |
| Persistence | **Resets** when the instance sleeps (about 5 min idle). If several instances run, each has its own data. | Persistent |
| Same business rules | Yes: numbering, idempotency, retries and concurrency are covered by `DemoModeTests` | Yes |

## A. Demo mode (no databases)

1. Run `vercel link` in the repository root, then set these production environment variables:

   | Name | Value |
   | --- | --- |
   | `PORT` | `8080` |
   | `DemoMode__Enabled` | `true` |
   | `Swagger__Enabled` | `true` |

2. Run `vercel deploy --prod`. That's all: on start, the API creates the SQLite schema and loads the Thai sample data.

To try demo mode locally: `docker run -p 8080:8080 -e DemoMode__Enabled=true -e Swagger__Enabled=true <image built from Dockerfile.vercel>`.

Demo mode builds the schema from the EF model (`EnsureCreated`), because the migrations are SQL Server only. The document-number upsert is written separately for SQLite, and SQLite allows one writer at a time, so concurrent issues still get unique, consecutive numbers. There is no `rowversion` on SQLite; overpayment is still prevented because each payment reads the balance inside a write transaction.

## B. Real databases


Runs the API on Vercel's free **Hobby** plan as a container function, with free databases:

| Part | Service (free tier) | Limits that matter for a demo |
| --- | --- | --- |
| API | Vercel Hobby, built from `Dockerfile.vercel` | Personal, non-commercial use only. Scales to zero after 5 min idle. |
| SQL Server | [Azure SQL Database free offer](https://learn.microsoft.com/azure/azure-sql/database/free-offer) | 100,000 vCore-seconds + 32 GB per month; auto-pauses when idle |
| MongoDB | [MongoDB Atlas Free cluster](https://www.mongodb.com/docs/atlas/reference/free-shared-limitations/) | 512 MB, no backups; idle clusters may be removed |

> **Expect a slow first request.** After a quiet period, both the Vercel container and Azure SQL are asleep. The first request wakes both and can take 10–60 seconds; EF Core retries while Azure SQL resumes. Requests after that are fast.

> **Demo only.** The database firewalls below are open to all IPs, because Vercel's and GitHub's outbound IPs change. Use long random passwords, and don't put real customer data here.

Everything stays in the Singapore region to keep the API close to the databases: `vercel.json` pins Vercel to `sin1`.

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
