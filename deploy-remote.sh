#!/bin/bash

# Batalj Remote Deployment Script for Unraid
# Usage: ./deploy-remote.sh [server-address] [action] [target]

set -e

# Colors for output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
NC='\033[0m' # No Color

# Configuration
SERVER=${1:-""}
ACTION=${2:-deploy}
TARGET=${3:-all}
REMOTE_USER=${REMOTE_USER:-root}
REMOTE_PATH=${REMOTE_PATH:-/mnt/user/appdata/batalj/dist}
CONFIG_PATH=${CONFIG_PATH:-/mnt/user/appdata/batalj}
PROJECT_NAME="batalj"

# Map target names to docker compose service names
resolve_service() {
    case $1 in
        webapp)   echo "webapp" ;;
        backend)  echo "backend" ;;
        database) echo "mongodb" ;;
        all)      echo "" ;;
        *)        print_message "$RED" "Error: Invalid target '$1'. Use: webapp, backend, database, all"; exit 1 ;;
    esac
}

# Print colored message
print_message() {
    local color=$1
    local message=$2
    echo -e "${color}${message}${NC}"
}

# Print usage
usage() {
    echo "Usage: $0 <server-address> [action] [target]"
    echo ""
    echo "Arguments:"
    echo "  server-address  - IP address or hostname of Unraid server"
    echo ""
    echo "Actions:"
    echo "  deploy          - Deploy application to server (default)"
    echo "  start           - Start services on server"
    echo "  stop            - Stop services on server"
    echo "  restart         - Restart services on server"
    echo "  logs            - Show logs from server"
    echo "  status          - Show service status"
    echo "  cleanup         - Remove old images and containers"
    echo "  copy            - Just copies the files"
    echo ""
    echo "Targets:"
    echo "  all             - All services (default)"
    echo "  webapp          - Webapp only"
    echo "  backend         - Backend only"
    echo "  database        - Database only"
    echo ""
    echo "Environment variables:"
    echo "  REMOTE_USER     - SSH user (default: root)"
    echo "  REMOTE_PATH     - Deployment path (default: /mnt/user/appdata/batalj/dist)"
    echo "  CONFIG_PATH     - Path for config files (default: /mnt/user/appdata/batalj)"
    echo ""
    echo "Examples:"
    echo "  $0 192.168.1.100 deploy"
    echo "  $0 192.168.1.100 deploy webapp"
    echo "  $0 192.168.1.100 restart backend"
    echo "  $0 unraid.local logs backend"
    exit 1
}

# Check if server address is provided
if [ -z "$SERVER" ]; then
    print_message "$RED" "Error: Server address is required"
    usage
fi

# Validate action
if [[ ! "$ACTION" =~ ^(deploy|start|stop|restart|logs|status|cleanup|copy)$ ]]; then
    print_message "$RED" "Error: Invalid action '$ACTION'"
    usage
fi

# Resolve target to docker compose service name
SERVICE=$(resolve_service "$TARGET")

# SSH connection test
print_message "$BLUE" "Testing connection to $REMOTE_USER@$SERVER..."
if ! ssh -o ConnectTimeout=5 -o BatchMode=yes "$REMOTE_USER@$SERVER" exit 2>/dev/null; then
    print_message "$RED" "Error: Cannot connect to $SERVER"
    print_message "$YELLOW" "Make sure SSH key authentication is set up:"
    print_message "$YELLOW" "  ssh-copy-id $REMOTE_USER@$SERVER"
    exit 1
fi
print_message "$GREEN" "Connection successful!"

# Helper: run docker compose on remote
remote_compose() {
    local cmd="$*"
    ssh "$REMOTE_USER@$SERVER" "
        cd $REMOTE_PATH
        if docker compose version &> /dev/null; then
            docker compose $cmd
        else
            docker-compose $cmd
        fi
    "
}

# Execute action
case $ACTION in
    copy)
        print_message "$BLUE" "Deploying $PROJECT_NAME to $SERVER..."

        # Create remote directory
        print_message "$YELLOW" "Creating remote directory..."
        ssh "$REMOTE_USER@$SERVER" "mkdir -p $REMOTE_PATH"

        # Sync files to server (excluding node_modules, .git, etc)
        print_message "$YELLOW" "Syncing files to server..."
        rsync -avz --delete \
            --exclude 'node_modules' \
            --exclude '.git' \
            --exclude '.vscode' \
            --exclude '.idea' \
            --exclude 'dist' \
            --exclude '*.log' \
            --exclude 'webapp/.vscode' \
            --exclude 'mongodb_data_dev' \
            --exclude 'appsettings.*.json' \
            --exclude 'appsettings.json' \
            --exclude 'deploy.sh' \
            --exclude 'deploy-remote.sh' \
            --exclude '.env' \
            --exclude 'bin' \
            --exclude 'obj' \
            ./ "$REMOTE_USER@$SERVER:$REMOTE_PATH/"

        # Check if .env exists, if not copy from example
        print_message "$YELLOW" "Checking environment configuration..."
        ssh "$REMOTE_USER@$SERVER" "
            cd $CONFIG_PATH
            if [ ! -f .env ]; then
                echo 'Creating .env from .env.example...'
                cp $REMOTE_PATH/.env.example .env
                echo 'Please edit .env file with your configuration!'
            fi

            cp .env $REMOTE_PATH/.env
        "
        ;;
    deploy)
        print_message "$BLUE" "Deploying $PROJECT_NAME ($TARGET) to $SERVER..."

        # Create remote directory
        print_message "$YELLOW" "Creating remote directory..."
        ssh "$REMOTE_USER@$SERVER" "mkdir -p $REMOTE_PATH"

        # Sync files to server (excluding node_modules, .git, etc)
        print_message "$YELLOW" "Syncing files to server..."
        rsync -avz --delete \
            --exclude 'node_modules' \
            --exclude '.git' \
            --exclude '.vscode' \
            --exclude '.idea' \
            --exclude 'dist' \
            --exclude '*.log' \
            --exclude 'webapp/.vscode' \
            --exclude 'mongodb_data_dev' \
            --exclude 'appsettings.*.json' \
            --exclude 'appsettings.json' \
            --exclude 'deploy.sh' \
            --exclude 'deploy-remote.sh' \
            --exclude '.env' \
            --exclude 'bin' \
            --exclude 'obj' \
            ./ "$REMOTE_USER@$SERVER:$REMOTE_PATH/"

        # Check if .env exists, if not copy from example
        print_message "$YELLOW" "Checking environment configuration..."
        ssh "$REMOTE_USER@$SERVER" "
            cd $CONFIG_PATH
            if [ ! -f .env ]; then
                echo 'Creating .env from .env.example...'
                cp $REMOTE_PATH/.env.example .env
                echo 'Please edit .env file with your configuration!'
            fi

            cp .env $REMOTE_PATH/.env
        "

        # Build and start services
        print_message "$YELLOW" "Building and starting ${TARGET}..."
        if [ -n "$SERVICE" ]; then
            remote_compose "up -d --no-deps --build $SERVICE"
        else
            remote_compose "down"
            remote_compose "up -d --build"
        fi

        print_message "$GREEN" "Deployment successful!"
        ;;

    start)
        print_message "$YELLOW" "Starting ${TARGET} on $SERVER..."
        remote_compose "up -d $SERVICE"
        print_message "$GREEN" "Services started!"
        ;;

    stop)
        print_message "$YELLOW" "Stopping ${TARGET} on $SERVER..."
        if [ -n "$SERVICE" ]; then
            remote_compose "stop $SERVICE"
        else
            remote_compose "down"
        fi
        print_message "$GREEN" "Services stopped!"
        ;;

    restart)
        print_message "$YELLOW" "Restarting ${TARGET} on $SERVER..."
        remote_compose "restart $SERVICE"
        print_message "$GREEN" "Services restarted!"
        ;;

    logs)
        print_message "$YELLOW" "Showing logs for ${TARGET} from $SERVER (Ctrl+C to exit)..."
        remote_compose "logs -f $SERVICE"
        ;;

    status)
        print_message "$YELLOW" "Service status on $SERVER:"
        remote_compose "ps $SERVICE"
        ;;

    cleanup)
        print_message "$YELLOW" "Cleaning up old images and containers on $SERVER..."
        ssh "$REMOTE_USER@$SERVER" "
            docker system prune -f
            docker image prune -a -f
        "
        print_message "$GREEN" "Cleanup complete!"
        ;;
esac
