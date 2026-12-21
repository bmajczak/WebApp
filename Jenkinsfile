def securityReport(String scanner) {
    catchError(buildResult: 'SUCCESS', stageResult: 'UNSTABLE', catchInterruptions: false,
               message: "Incomplete security scan: ${scanner}") {
        def report = "security-${scanner}.json"
        def status = sh(script: "bash ci/security-scan.sh ${scanner} > ${report}", returnStatus: true)
        if (status == 0 || status == 42) {
            archiveArtifacts artifacts: report
        }
        if (status != 0) {
            error("${scanner} scan incomplete (exit ${status})")
        }
    }
}

pipeline {
    agent any

    parameters {
        booleanParam(name: 'SCAN_ONLY', defaultValue: true, description: 'Run checks, tests, local image build and scans. Skip ECR, EKS and Helm deployment. PUBLIC_DEMO is ignored.')
        booleanParam(name: 'PUBLIC_DEMO', defaultValue: false, description: 'Expose read-only HTTP via a billable public ALB. Disable to remove it.')
    }

    options {
        disableConcurrentBuilds()
    }

    environment {
        AWS_CLI_AUTO_PROMPT = 'off'
        AWS_PAGER = ''
        AWS_REGION = 'eu-central-1'
        ECR_REGISTRY = '332428815411.dkr.ecr.eu-central-1.amazonaws.com'
        ECR_REPOSITORY = 'devsecops/webapp'
        EKS_CLUSTER = 'eks_cluster'
        K8S_NAMESPACE = 'devsecops'
        HELM_RELEASE = 'app'
        HELM_CHART = './helm/webapp'
    }

    stages {
        stage('Checkout') {
            steps {
                checkout scm
            }
        }

        stage('Secrets - Gitleaks') {
            steps {
                script {
                    securityReport('gitleaks')
                }
            }
        }

        stage('SAST - Semgrep') {
            steps {
                script {
                    securityReport('semgrep')
                }
            }
        }

        stage('Validate Helm chart') {
            steps {
                sh '''
                    helm lint "$HELM_CHART" --strict --set-string image.tag="$BUILD_NUMBER"
                '''
            }
        }

        stage('Unit tests') {
            steps {
                sh '''
                    git archive HEAD src tests WebApp.sln | docker run --rm -i \
                      --user app --workdir /tmp \
                      mcr.microsoft.com/dotnet/sdk:8.0 \
                      sh -ec 'tar -xf - && dotnet test WebApp.sln --configuration Release'
                '''
            }
        }

        stage('Build image') {
            steps {
                sh '''
                    docker build \
                      -t ${ECR_REGISTRY}/${ECR_REPOSITORY}:${BUILD_NUMBER} .
                '''
            }
        }

        stage('Image vulnerabilities - Trivy') {
            steps {
                script {
                    securityReport('trivy')
                }
            }
        }

        stage('Login to ECR') {
            when { expression { params.SCAN_ONLY == false } }
            steps {
                sh '''
                    aws ecr get-login-password \
                      --region ${AWS_REGION} \
                    | docker login \
                      --username AWS \
                      --password-stdin \
                      ${ECR_REGISTRY}
                '''
            }
        }

        stage('Push image') {
            when { expression { params.SCAN_ONLY == false } }
            steps {
                sh '''
                    docker push \
                      ${ECR_REGISTRY}/${ECR_REPOSITORY}:${BUILD_NUMBER}
                '''
            }
        }

        stage('Configure EKS access') {
            when { expression { params.SCAN_ONLY == false } }
            steps {
                script {
                    env.KUBECONFIG = "${pwd(tmp: true)}/eks-${env.BUILD_NUMBER}.yaml"
                }
                sh '''
                    umask 077
                    aws eks update-kubeconfig --region "$AWS_REGION" --name "$EKS_CLUSTER" --kubeconfig "$KUBECONFIG"
                '''
            }
        }

        stage('Deploy with Helm') {
            when { expression { params.SCAN_ONLY == false } }
            steps {
                sh '''
                    kubectl get secret db-secret -n "$K8S_NAMESPACE" -o 'go-template={{if .data.connectionString}}present{{end}}' | grep -qx present || {
                        echo "Cannot verify db-secret.connectionString in $K8S_NAMESPACE" >&2
                        exit 1
                    }

                    helm upgrade --install "$HELM_RELEASE" "$HELM_CHART" \
                      --namespace "$K8S_NAMESPACE" \
                      --set publicDemo="${PUBLIC_DEMO:-false}" \
                      --set-string image.repository="$ECR_REGISTRY/$ECR_REPOSITORY" \
                      --set-string image.tag="$BUILD_NUMBER" \
                      --wait --rollback-on-failure --timeout 5m
                '''
            }
        }
    }

    post {
        always {
            script {
                if (env.KUBECONFIG == "${pwd(tmp: true)}/eks-${env.BUILD_NUMBER}.yaml") {
                    sh 'rm -f -- "$KUBECONFIG"'
                }
            }
        }
    }
}
