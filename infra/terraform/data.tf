# ---------- SQL Server on RDS ----------

# Restricted special characters so the password never breaks the ';'-separated connection string.
resource "random_password" "db" {
  length           = 32
  special          = true
  override_special = "!#%*-_=+"
}

resource "aws_db_subnet_group" "this" {
  name       = "${local.name}-db"
  subnet_ids = aws_subnet.private[*].id
}

resource "aws_db_instance" "sql" {
  identifier     = "${local.name}-sql"
  engine         = var.db_engine
  engine_version = var.db_engine_version
  instance_class = var.db_instance_class
  license_model  = "license-included"

  allocated_storage = var.db_allocated_storage
  storage_type      = "gp3"
  storage_encrypted = var.db_storage_encrypted

  username = "mi_admin"
  password = random_password.db.result

  db_subnet_group_name   = aws_db_subnet_group.this.name
  vpc_security_group_ids = [aws_security_group.db.id]
  publicly_accessible    = false
  multi_az               = false # Express edition is single-AZ only

  backup_retention_period    = var.db_backup_retention_days
  auto_minor_version_upgrade = true
  deletion_protection        = var.db_deletion_protection
  skip_final_snapshot        = false
  final_snapshot_identifier  = "${local.name}-sql-final"

  # The application database (MiniInvoice) is created by EF Core migrations on first start.
}

# ---------- secrets read by the API task ----------

resource "aws_secretsmanager_secret" "sql_connection" {
  name                    = "${local.name}/sql-connection-string"
  description             = "ConnectionStrings__SqlServer for the API"
  recovery_window_in_days = 7
}

resource "aws_secretsmanager_secret_version" "sql_connection" {
  secret_id = aws_secretsmanager_secret.sql_connection.id

  # Encrypt=True encrypts traffic. TrustServerCertificate=True skips verifying the RDS certificate,
  # because the RDS CA is not in the container's trust store. To verify it, add the RDS CA bundle
  # to the image and set TrustServerCertificate=False.
  secret_string = join(";", [
    "Server=${aws_db_instance.sql.address},${aws_db_instance.sql.port}",
    "Database=MiniInvoice",
    "User Id=${aws_db_instance.sql.username}",
    "Password=${random_password.db.result}",
    "Encrypt=True",
    "TrustServerCertificate=True",
  ])
}

resource "aws_secretsmanager_secret" "mongo_connection" {
  name                    = "${local.name}/mongo-connection-string"
  description             = "Mongo__ConnectionString (MongoDB Atlas) for the API"
  recovery_window_in_days = 7
}

resource "aws_secretsmanager_secret_version" "mongo_connection" {
  secret_id     = aws_secretsmanager_secret.mongo_connection.id
  secret_string = var.mongo_connection_string
}
