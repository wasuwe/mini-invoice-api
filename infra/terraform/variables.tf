variable "aws_region" {
  description = "AWS region. ap-southeast-1 (Singapore) has every service used here; check RDS SQL Server availability before choosing ap-southeast-7 (Bangkok)."
  type        = string
  default     = "ap-southeast-1"
}

variable "project" {
  description = "Prefix for resource names."
  type        = string
  default     = "mini-invoice"
}

variable "environment" {
  description = "Environment name, part of every resource name."
  type        = string
  default     = "prod"
}

variable "vpc_cidr" {
  type    = string
  default = "10.20.0.0/16"
}

# ---------- API (ECS Fargate) ----------

variable "image_tag" {
  description = "Tag of the API image in ECR. The deploy workflow pushes both the commit SHA and 'latest'."
  type        = string
  default     = "latest"
}

variable "api_cpu" {
  description = "Fargate CPU units (256 = 0.25 vCPU)."
  type        = number
  default     = 256
}

variable "api_memory" {
  description = "Fargate memory in MiB."
  type        = number
  default     = 512
}

variable "api_desired_count" {
  description = "Number of API tasks. EF Core 9+ takes a lock while migrating, so more than one task can start at once safely."
  type        = number
  default     = 1
}

variable "apply_migrations_on_startup" {
  description = "Run EF Core migrations when a task starts. Simple for a demo; for strict environments run them as a separate step."
  type        = bool
  default     = true
}

variable "certificate_arn" {
  description = "ACM certificate ARN for HTTPS on the load balancer. Empty = HTTP only (port 80)."
  type        = string
  default     = ""
}

variable "log_retention_days" {
  type    = number
  default = 14
}

# ---------- SQL Server (RDS) ----------

variable "db_instance_class" {
  description = "RDS instance class. db.t3.micro is the smallest class SQL Server Express supports."
  type        = string
  default     = "db.t3.micro"
}

variable "db_engine" {
  description = "sqlserver-ex (Express: no license cost, 10 GB database limit, single-AZ only) or sqlserver-web/sqlserver-se for more."
  type        = string
  default     = "sqlserver-ex"
}

variable "db_engine_version" {
  description = "Exact RDS SQL Server engine version, or null to let AWS choose the current default."
  type        = string
  default     = null
}

variable "db_allocated_storage" {
  description = "Storage in GB (minimum 20 for SQL Server)."
  type        = number
  default     = 20
}

variable "db_storage_encrypted" {
  description = "Encrypt the RDS storage. If AWS rejects encryption for the chosen edition/class, set false or pick another class."
  type        = bool
  default     = true
}

variable "db_deletion_protection" {
  description = "Block `terraform destroy` from deleting the database. Set false (and apply) before tearing down."
  type        = bool
  default     = true
}

variable "db_backup_retention_days" {
  type    = number
  default = 7
}

# ---------- MongoDB (Atlas) ----------

variable "mongo_connection_string" {
  description = "MongoDB Atlas connection string (mongodb+srv://user:pass@cluster/...). Stored in Secrets Manager. Pass via TF_VAR_mongo_connection_string, not a committed file."
  type        = string
  sensitive   = true
}

variable "mongo_database" {
  type    = string
  default = "mini_invoice"
}

# ---------- GitHub Actions deploy ----------

variable "github_repository" {
  description = "owner/repo allowed to deploy through GitHub OIDC, e.g. wasuwe/mini-invoice-api. Empty = no deploy role."
  type        = string
  default     = ""
}

variable "github_deploy_branch" {
  description = "Only workflows running on this branch can assume the deploy role."
  type        = string
  default     = "main"
}

variable "github_oidc_provider_arn" {
  description = "ARN of an existing GitHub OIDC provider in the account. Empty = create one (an account can have only one)."
  type        = string
  default     = ""
}
