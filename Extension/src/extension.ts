import * as vscode from 'vscode'
import * as debuggerClient from './debugger-client'
import * as profiling from './profiling'
import * as utils from './utils'
import * as net from 'net'
import * as rpc from 'vscode-jsonrpc/node'
import * as path from 'path'
import { connectAsync, connectManyAsync } from './tcp'
import { DebugSessionHub } from './debugger-hub'

export let log: vscode.LogOutputChannel
export let token: string | null = null
export let gameClientEnv: GameClientEnvironment | null = null

export type GameUnit = {
    id: string,
    name: string,
    signal: string,
    source: string | null,
    versionLocked: boolean,
}

export type CompiledSource = {
    version: number,
    success: boolean,
    uri: string,
}

export type GameClientEnvironment = {
    scriptsPath: string | null,
}

export type ClientAuthenticationResponse = {
    success: true,
    token: string,
    env: GameClientEnvironment,
} | {
    success: false,
}

let serverConnection: net.Socket | null = null
export let serverConnectionRpc: rpc.MessageConnection | null = null
export let debuggerHub: DebugSessionHub | null = null

export function activate(context: vscode.ExtensionContext) {
    log = vscode.window.createOutputChannel("Nothingame Extension", { log: true })

    const connectionStatusItem = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Right)
    context.subscriptions.push(connectionStatusItem)

    connectionStatusItem.show()
    connectionStatusItem.text = `$(remote) Disconnected`
    connectionStatusItem.command = `${utils.extensionId}.authenticate`
    connectionStatusItem.tooltip = 'Authenticate'
    connectionStatusItem.backgroundColor = undefined

    const authenticateClient = async () => {
        const socket = await connectAsync('127.0.0.1', 8051)
        context.subscriptions.push({ dispose() { socket.destroy() } })

        const connection = rpc.createMessageConnection(
            new rpc.StreamMessageReader(socket),
            new rpc.StreamMessageWriter(socket))
        context.subscriptions.push(connection)

        connection.listen()

        try {
            log.debug(`[ExtClient] Authenticating ...`)
            return await connection.sendRequest<ClientAuthenticationResponse>('authenticate')
        } finally {
            connection.end()
            connection.dispose()
            socket.end(() => {
                socket.destroy()
            })
        }
    }

    const authenticateServer = async (token: string) => {
        log.info(`Authenticated with`, token)

        log.info(`Connecting to server extension host ...`)
        let portTry = 8052
        let tries = 1
        const socket = await connectManyAsync('127.0.0.1', () => tries-- <= 0 ? undefined : portTry++)
        context.subscriptions.push({ dispose() { socket.destroy() } })

        log.info(`Connected to server extension host ${socket.remoteAddress}:${socket.remotePort}`)

        const connectionRpc = rpc.createMessageConnection(new rpc.StreamMessageReader(socket), new rpc.StreamMessageWriter(socket), undefined)
        context.subscriptions.push(connectionRpc)
        const newDebuggerHub = new DebugSessionHub(connectionRpc, 'nothingame')
        context.subscriptions.push(newDebuggerHub)

        log.info(`Authenticating on the server host with ${token} ...`)
        const authRes = await connectionRpc.sendRequest('authenticate', token)
        log.info(`Authenticated on the server host`, authRes)

        sourcesTreeDataProvider.refresh()

        if (debuggerHub) {
            debuggerHub.dispose()
            debuggerHub = null
        }

        if (serverConnectionRpc) {
            serverConnectionRpc.dispose()
            serverConnectionRpc = null
        }

        if (serverConnection) {
            serverConnection.destroy()
            serverConnection = null
        }

        serverConnection = socket
        serverConnectionRpc = connectionRpc
        debuggerHub = newDebuggerHub

        connectionStatusItem.show()
        connectionStatusItem.text = `$(remote) Connected`
        connectionStatusItem.tooltip = undefined
        connectionStatusItem.command = undefined
        connectionStatusItem.backgroundColor = undefined

        serverConnection.once('close', () => {
            debuggerHub?.dispose()
            debuggerHub = null

            serverConnectionRpc?.dispose()
            serverConnectionRpc = null
            serverConnection = null

            connectionStatusItem.show()
            connectionStatusItem.text = `$(remote) Disconnected`
            connectionStatusItem.command = `${utils.extensionId}.authenticate`
            connectionStatusItem.tooltip = 'Authenticate'
            connectionStatusItem.backgroundColor = new vscode.ThemeColor('statusBarItem.warningBackground')

            sourcesTreeDataProvider.refresh()
        })

        serverConnectionRpc.onClose(() => serverConnection?.destroy())
    }

    const authenticate = async () => {
        if (!token) {
            const clientAuthRes = await authenticateClient()
            if (!clientAuthRes.success) {
                throw new Error('Authentication failed')
            }
            token = clientAuthRes.token
            gameClientEnv = clientAuthRes.env
        }
        await authenticateServer(token)
    }

    context.subscriptions.push(vscode.commands.registerCommand(`${utils.extensionId}.sources.refresh`, () => {
        sourcesTreeDataProvider.refresh()
    }))

    context.subscriptions.push(vscode.commands.registerCommand(`${utils.extensionId}.authenticate.internal`, (_token: string) => {
        token = _token
        authenticateServer(token)
    }))

    context.subscriptions.push(vscode.commands.registerCommand(`${utils.extensionId}.source.compile`, async (item: CompiledSource) => {
        if (!serverConnectionRpc) {
            vscode.window.showErrorMessage(`Cannot compile source - Not connected`)
            return
        }
        const success = await serverConnectionRpc.sendRequest<boolean>('compile', { token: token, uri: item.uri, hotReload: false })
        if (!success) {
            vscode.window.showErrorMessage(`Failed to compile source`)
            return
        }
        sourcesTreeDataProvider.refresh()
    }))

    context.subscriptions.push(vscode.commands.registerCommand(`${utils.extensionId}.source.hotreload`, async (item: CompiledSource) => {
        if (!serverConnectionRpc) {
            vscode.window.showErrorMessage(`Cannot compile source - Not connected`)
            return
        }
        const success = await serverConnectionRpc.sendRequest<boolean>('compile', { token: token, uri: item.uri, hotReload: true })
        if (!success) {
            vscode.window.showErrorMessage(`Failed to compile source`)
            return
        }
        sourcesTreeDataProvider.refresh()
    }))

    context.subscriptions.push(vscode.commands.registerCommand(`${utils.extensionId}.unit.halt`, async (item: GameUnit) => {
        if (!serverConnectionRpc) {
            vscode.window.showErrorMessage(`Cannot halt unit - Not connected`)
            return
        }
        const success = await serverConnectionRpc.sendRequest<boolean>('unit-action', { token: token, unitId: item.id, action: 'halt' })
        if (!success) {
            vscode.window.showErrorMessage(`Failed to halt unit`)
            return
        }
        sourcesTreeDataProvider.refresh()
    }))

    context.subscriptions.push(vscode.commands.registerCommand(`${utils.extensionId}.unit.resume`, async (item: GameUnit) => {
        if (!serverConnectionRpc) {
            vscode.window.showErrorMessage(`Cannot resume unit - Not connected`)
            return
        }
        const success = await serverConnectionRpc.sendRequest<boolean>('unit-action', { token: token, unitId: item.id, action: 'resume' })
        if (!success) {
            vscode.window.showErrorMessage(`Failed to resume unit`)
            return
        }
        sourcesTreeDataProvider.refresh()
    }))

    context.subscriptions.push(vscode.commands.registerCommand(`${utils.extensionId}.unit.reset`, async (item: GameUnit) => {
        if (!serverConnectionRpc) {
            vscode.window.showErrorMessage(`Cannot reset unit - Not connected`)
            return
        }
        const success = await serverConnectionRpc.sendRequest<boolean>('unit-action', { token: token, unitId: item.id, action: 'reset' })
        if (!success) {
            vscode.window.showErrorMessage(`Failed to reset unit`)
            return
        }
        sourcesTreeDataProvider.refresh()
    }))

    context.subscriptions.push(vscode.commands.registerCommand(`${utils.extensionId}.authenticate`, () => {
        const _auth = () => authenticate()
            .catch(error => {
                log.error(error)
                vscode.window.showErrorMessage(`Authentication failed. See logs for details`, 'Retry', 'View Logs')
                    .then(res => {
                        if (res === 'Retry') {
                            _auth()
                        } else if (res === 'View Logs') {
                            log.show(false)
                        }
                    })
            })

        _auth()
    }))

    context.subscriptions.push(vscode.window.registerUriHandler({
        async handleUri(uri) {
            log.trace(`Handling uri ${uri} ...`)

            const url = URL.parse(uri.toString(true))
            if (!url) {
                log.warn(`Invalid uri ${uri}`)
                vscode.window.showErrorMessage(`Invalid URI "${uri.toString()}"`)
                return
            }

            switch (url.pathname) {
                case '/debug': {
                    const ghost = url.searchParams.get('ghost')
                    const _token = url.searchParams.get('token')
                    const name = url.searchParams.get('name') ?? `Unit ${ghost}`

                    if (!ghost) {
                        log.warn(`Invalid URI ${uri.toString()}: Parameter "ghost" is required`)
                        vscode.window.showErrorMessage(`Invalid URI ${uri.toString()}: Parameter "ghost" is required`)
                        break
                    }

                    if (!_token) {
                        log.warn(`Invalid URI ${uri.toString()}: Parameter "token" is required`)
                        vscode.window.showErrorMessage(`Invalid URI ${uri.toString()}: Parameter "token" is required`)
                        break
                    }

                    if (token !== _token) {
                        token = _token
                        await authenticateServer(token)
                    }

                    log.debug(`[Debugger] Try to start debugging ghost ${ghost} ...`)

                    debuggerClient.startDebugging(_token, ghost, name)
                    break
                }
                case '/authenticate': {
                    const _token = url.searchParams.get('token')

                    if (!_token) {
                        log.warn(`Invalid URI "${uri.toString()}": Parameter "token" is required`)
                        vscode.window.showErrorMessage(`Invalid URI "${uri.toString()}": Parameter "token" is required`)
                        break
                    }

                    token = _token
                    await authenticateServer(token)
                    break
                }
                default:
                    vscode.window.showErrorMessage(`Invalid URI "${uri.toString()}": Unknown pathname "${url.pathname}"`)
                    break
            }
        },
    }))

    const sourcesTreeDataProvider = new class implements vscode.TreeDataProvider<CompiledSource | GameUnit> {
        constructor() { }

        private _onDidChangeTreeData = new vscode.EventEmitter<CompiledSource | GameUnit | undefined>();
        readonly onDidChangeTreeData = this._onDidChangeTreeData.event;

        refresh(): void {
            this._onDidChangeTreeData.fire(undefined)
        }

        getTreeItem(element: CompiledSource | GameUnit): vscode.TreeItem {
            if ('uri' in element) {
                if (!element.uri) {
                    const res = new vscode.TreeItem('No Source', vscode.TreeItemCollapsibleState.Collapsed)
                    res.iconPath = new vscode.ThemeIcon('circle-slash', new vscode.ThemeColor('disabledForeground'))
                    return res
                } else {
                    const res = new vscode.TreeItem(element.uri, vscode.TreeItemCollapsibleState.Collapsed)
                    res.contextValue = `${utils.extensionId}.source`
                    if (gameClientEnv?.scriptsPath && !element.uri.includes('//')) {
                        const p = vscode.Uri.file(path.join(gameClientEnv.scriptsPath, element.uri))
                        res.resourceUri = p
                        res.command = {
                            command: 'vscode.open',
                            title: 'Open File',
                            arguments: [p],
                        }
                    }

                    if (!element.success) {
                        res.iconPath = new vscode.ThemeIcon('error', new vscode.ThemeColor('errorForeground'))
                    } else {
                        res.iconPath = new vscode.ThemeIcon('file-code')
                    }
                    return res
                }
            } else {
                const res = new vscode.TreeItem(element.name, vscode.TreeItemCollapsibleState.None)
                res.tooltip = `${element.source ?? 'No source'}${element.versionLocked ? ' (locked)' : ''}`
                res.contextValue = `${utils.extensionId}.entity.${element.signal}`
                res.iconPath = ({
                    'off': new vscode.ThemeIcon(element.versionLocked ? 'lock-small' : 'circle-slash', new vscode.ThemeColor('disabledForeground')),
                    'debugged': new vscode.ThemeIcon(element.versionLocked ? 'lock-small' : 'debug'),
                    'running': new vscode.ThemeIcon(element.versionLocked ? 'lock-small' : 'circle-filled'),
                    'halted': new vscode.ThemeIcon(element.versionLocked ? 'lock-small' : 'circle-outline'),
                    'crashed': new vscode.ThemeIcon(element.versionLocked ? 'lock-small' : 'warning', new vscode.ThemeColor('errorForeground')),
                })[element.signal]
                return res
            }
        }

        async getChildren(element?: CompiledSource | GameUnit): Promise<CompiledSource[] | GameUnit[]> {
            if (!serverConnectionRpc) return []
            if (!token) return []

            if (!element) {
                const sources = await serverConnectionRpc.sendRequest<CompiledSource[]>('sources', { token: token })
                if (!sources.some(v => !v.uri)) sources.push({ success: true, uri: '', version: 0 })
                sources.sort((a, b) => a.uri < b.uri ? -1 : a.uri > b.uri ? 1 : 0)
                return sources
            } else if ('uri' in element) {
                const units = await serverConnectionRpc.sendRequest<GameUnit[]>('units', { token: token, sourceUri: element.uri })
                units.sort((a, b) => a.id < b.id ? -1 : a.id > b.id ? 1 : 0)
                return units
            }
            return []
        }
    }()
    context.subscriptions.push(vscode.window.createTreeView('sources', { treeDataProvider: sourcesTreeDataProvider }))

    debuggerClient.activate(context)
    profiling.activate(context)
}

export function deactivate() {
    debuggerClient.deactivate()
}
