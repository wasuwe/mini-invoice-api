output "api_url" {
  description = "Public URL of the API (try /health/ready)."
  value       = "${local.https_enabled ? "https" : "http"}://${aws_lb.this.dns_name}"
}

output "ecr_repository_url" {
  description = "Push the API image here."
  value       = aws_ecr_repository.api.repository_url
}

output "ecs_cluster_name" {
  value = aws_ecs_cluster.this.name
}

output "ecs_service_name" {
  value = aws_ecs_service.api.name
}

output "github_deploy_role_arn" {
  description = "Set as the AWS_DEPLOY_ROLE_ARN repository variable in GitHub."
  value       = local.github_deploy_enabled ? aws_iam_role.github_deploy[0].arn : null
}

output "rds_endpoint" {
  description = "Private SQL Server endpoint (reachable only from the API tasks)."
  value       = aws_db_instance.sql.address
}
