#!/bin/bash

# DbContext
git add Data/TmsDbContext.cs
git commit -m "feat(DbContext): add TmsDbContext for EF Core integration"

# Entities
git add Entities/Assessment.cs
git commit -m "feat(entities): The Assessment entity is added"
git add Entities/Certificate.cs
git commit -m "feat(entities): The Certificate entity is added"
git add Entities/Course.cs
git commit -m "feat(entities): The Course entity is added"
git add Entities/Enrollment.cs
git commit -m "feat(entities): The Enrollment entity is added"
git add Entities/Student.cs
git commit -m "feat(entities): The Student entity is added"

# Migrations
git add Migrations/
git commit -m "chore(migrations): add InitialCreate EF Core migrations"

# Project + docs
git add README.md
git commit -m "docs(readme): update instructions"
git add README.pdf
git commit -m "docs(readme): add PDF version"
git add TmsApi.csproj
git commit -m "chore(project): update project file"

