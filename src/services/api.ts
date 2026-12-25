import Taro from '@tarojs/taro'

export type MoodKey = 'warm' | 'lonely' | 'hopeful' | 'tired' | 'calm'

export interface Letter {
  id: number
  nickname: string
  content: string
  mood: MoodKey
  likeCount: number
  replyCount: number
  liked: boolean
  createdAt: string
  /** 1=公开 0=被隐藏（仅作者可见） 2=作者已撤回 */
  status?: number
  /** 最后一封有效回信的时间，没有回信时为空 */
  lastReplyAt?: string
}

export interface Reply {
  id: number
  nickname: string
  content: string
  createdAt: string
}

export interface LetterDetail {
  letter: Letter
  replies: Reply[]
}

export interface LetterPage {
  items: Letter[]
  page: number
  pageSize: number
  hasMore: boolean
}

/** 云托管环境与服务名，部署后无需改动 */
const CLOUD_ENV = 'prod-d3ggen39m6dfe3943'
const CLOUD_SERVICE = 'dotnet-huov'

/** H5 预览没有云托管环境，使用本地模拟数据；小程序端走真实接口 */
export const useMock = process.env.TARO_ENV === 'h5'

export const MOODS: Array<{ key: MoodKey | 'all'; label: string }> = [
  { key: 'all', label: '全部' },
  { key: 'warm', label: '温暖' },
  { key: 'lonely', label: '孤独' },
  { key: 'hopeful', label: '期待' },
  { key: 'tired', label: '疲惫' },
  { key: 'calm', label: '平静' }
]

export const MOOD_LABEL: Record<string, string> = MOODS.reduce<Record<string, string>>((acc, item) => {
  acc[item.key] = item.label
  return acc
}, {})

export function formatTime(value: string): string {
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) {
    return ''
  }
  const diff = Date.now() - date.getTime()
  if (diff < 60 * 1000) {
    return '刚刚'
  }
  if (diff < 60 * 60 * 1000) {
    return `${Math.floor(diff / 60000)} 分钟前`
  }
  if (diff < 24 * 60 * 60 * 1000) {
    return `${Math.floor(diff / 3600000)} 小时前`
  }
  const month = `${date.getMonth() + 1}`.padStart(2, '0')
  const day = `${date.getDate()}`.padStart(2, '0')
  return `${month}-${day} ${`${date.getHours()}`.padStart(2, '0')}:${`${date.getMinutes()}`.padStart(2, '0')}`
}

let cloudInitialized = false

/** 云托管调用错误对象，仅服务端返回过响应时带 statusCode */
interface CloudError extends Error {
  statusCode?: number
}

/** 冷启动重试：最多重试 2 次，每次间隔 800ms */
const RETRY_LIMIT = 2
const RETRY_DELAY = 800
/** 单次请求超时，避免冷启动时界面一直停在加载中 */
const REQUEST_TIMEOUT = 10000

function delay(ms: number): Promise<void> {
  return new Promise(resolve => {
    setTimeout(resolve, ms)
  })
}

function callCloud<T>(path: string, method: 'GET' | 'POST' | 'DELETE', data?: Record<string, unknown>): Promise<T> {
  const cloud = (Taro as unknown as { cloud?: { callContainer?: Function; init?: Function } }).cloud
  const callContainer = cloud && cloud.callContainer
  if (!cloud || typeof callContainer !== 'function') {
    return Promise.reject(new Error('当前基础库不支持云托管调用，请升级微信版本'))
  }
  // 云托管调用前必须先初始化云环境，否则报 Cloud API isn't enabled
  if (!cloudInitialized && typeof cloud.init === 'function') {
    cloud.init({ env: CLOUD_ENV, traceUser: true })
    cloudInitialized = true
  }
  // 单次调用：服务端应答按 statusCode 判定，网络错误由 reject 抛出；超时视为网络错误以便重试
  const once = (): Promise<T> =>
    new Promise<T>((resolve, reject) => {
      let settled = false
      let timer: ReturnType<typeof setTimeout> | null = null
      const finish = (fn: () => void) => {
        if (settled) return
        settled = true
        if (timer) clearTimeout(timer)
        fn()
      }
      timer = setTimeout(() => finish(() => reject(new Error('请求超时，请稍后再试'))), REQUEST_TIMEOUT)

      callContainer({
        config: { env: CLOUD_ENV },
        path,
        method,
        header: {
          'X-WX-SERVICE': CLOUD_SERVICE,
          'content-type': 'application/json'
        },
        data
      })
        .then((res: { statusCode: number; data: any }) => {
          finish(() => {
            if (res.statusCode >= 400) {
              const error = new Error((res.data && res.data.message) || '请求失败，请稍后再试') as CloudError
              error.statusCode = res.statusCode
              reject(error)
            } else {
              resolve(res.data as T)
            }
          })
        })
        .catch((err: unknown) => finish(() => reject(err)))
    })
  const run = (attempt: number): Promise<T> =>
    once().catch(err => {
      const error = err as CloudError
      // callContainer reject（网络错误，没有 statusCode）或 5xx 才重试；4xx 是业务错误，重试没有意义
      const retryable = !error || typeof error.statusCode !== 'number' || error.statusCode >= 500
      if (!retryable || attempt >= RETRY_LIMIT) {
        // 服务端返回过响应就沿用它的文案，纯网络失败统一给友好提示
        throw error && typeof error.statusCode === 'number' ? error : new Error('请求失败，请稍后再试')
      }
      // 服务实例缩容到 0 时首次请求常失败，稍等后重试
      return delay(RETRY_DELAY).then(() => run(attempt + 1))
    })
  return run(0)
}

// ---------- H5 预览用的本地模拟数据 ----------

const mockLetters: Letter[] = [
  {
    id: 101,
    nickname: '夜航的旅人',
    content: '今天在地铁里看见一个姑娘抱着一束快蔫掉的向日葵，她说要送给明天的自己。我忽然也想给三年后的我写点什么。',
    mood: 'warm',
    likeCount: 32,
    replyCount: 2,
    liked: false,
    createdAt: new Date(Date.now() - 1000 * 60 * 24).toISOString()
  },
  {
    id: 102,
    nickname: '雾里听雨',
    content: '加班到十一点，回家路上便利店的灯还亮着。买了一杯热豆浆，一个人喝完才上楼。',
    mood: 'lonely',
    likeCount: 18,
    replyCount: 1,
    liked: false,
    createdAt: new Date(Date.now() - 1000 * 60 * 90).toISOString()
  },
  {
    id: 103,
    nickname: '数星星',
    content: '面试的第五家终于给了 offer。想告诉去年那个在出租屋里哭了一整晚的自己，你没有白熬。',
    mood: 'hopeful',
    likeCount: 56,
    replyCount: 3,
    liked: true,
    createdAt: new Date(Date.now() - 1000 * 60 * 60 * 5).toISOString()
  }
]

const mockReplies: Record<number, Reply[]> = {
  101: [{ id: 1, nickname: '旧铁盒', content: '向日葵会记得你的，慢慢写就好。', createdAt: new Date(Date.now() - 600000).toISOString() }],
  102: [{ id: 2, nickname: '南风', content: '热豆浆很好，明天也记得喝。', createdAt: new Date(Date.now() - 300000).toISOString() }],
  103: []
}

let mockNextId = 200

export async function listLetters(params: { mood?: string; page?: number; pageSize?: number }): Promise<LetterPage> {
  const { mood = 'all', page = 1, pageSize = 10 } = params
  if (!useMock) {
    const query = `mood=${mood}&page=${page}&pageSize=${pageSize}`
    return callCloud<LetterPage>(`/api/letters?${query}`, 'GET')
  }
  const filtered = mood === 'all' ? mockLetters : mockLetters.filter(item => item.mood === mood)
  return { items: filtered.slice(0, pageSize), page, pageSize, hasMore: false }
}

export async function listMine(): Promise<LetterPage> {
  if (!useMock) {
    return callCloud<LetterPage>('/api/letters/mine?page=1&pageSize=30', 'GET')
  }
  return { items: mockLetters.filter(item => item.id >= 200), page: 1, pageSize: 30, hasMore: false }
}

export async function getLetter(id: number): Promise<LetterDetail> {
  if (!useMock) {
    return callCloud<LetterDetail>(`/api/letters/${id}`, 'GET')
  }
  const letter = mockLetters.find(item => item.id === id)
  if (!letter) {
    throw new Error('这封信已经不在了')
  }
  return { letter, replies: mockReplies[id] || [] }
}

export async function createLetter(payload: { content: string; mood: MoodKey; isPublic?: boolean }): Promise<{ id: number }> {
  if (!useMock) {
    return callCloud<{ id: number }>('/api/letters', 'POST', payload)
  }
  const letter: Letter = {
    id: mockNextId++,
    nickname: '雾里放空',
    content: payload.content,
    mood: payload.mood,
    likeCount: 0,
    replyCount: 0,
    liked: false,
    createdAt: new Date().toISOString(),
    status: 1
  }
  mockLetters.unshift(letter)
  mockReplies[letter.id] = []
  return { id: letter.id }
}

/** 撤回自己公开的信（后端软删除，撤回后从列表与信箱墙消失） */
export async function withdrawLetter(id: number): Promise<void> {
  if (!useMock) {
    await callCloud<{ ok: boolean }>(`/api/letters/${id}`, 'DELETE')
    return
  }
  const index = mockLetters.findIndex(item => item.id === id)
  if (index < 0) {
    throw new Error('这封信已经不在了')
  }
  mockLetters.splice(index, 1)
  mockReplies[id] = []
}

export async function toggleLike(id: number): Promise<{ liked: boolean; likeCount: number }> {
  if (!useMock) {
    return callCloud<{ liked: boolean; likeCount: number }>(`/api/letters/${id}/like`, 'POST')
  }
  const letter = mockLetters.find(item => item.id === id)
  if (!letter) {
    throw new Error('这封信已经不在了')
  }
  letter.liked = !letter.liked
  letter.likeCount = Math.max(0, letter.likeCount + (letter.liked ? 1 : -1))
  return { liked: letter.liked, likeCount: letter.likeCount }
}

export async function createReply(id: number, content: string): Promise<{ id: number }> {
  if (!useMock) {
    return callCloud<{ id: number }>(`/api/letters/${id}/replies`, 'POST', { content })
  }
  const reply: Reply = {
    id: Date.now(),
    nickname: '赶路的我',
    content,
    createdAt: new Date().toISOString()
  }
  mockReplies[id] = [...(mockReplies[id] || []), reply]
  const letter = mockLetters.find(item => item.id === id)
  if (letter) {
    letter.replyCount += 1
  }
  return { id: reply.id }
}

export async function reportLetter(id: number, reason: string): Promise<void> {
  if (!useMock) {
    await callCloud(`/api/letters/${id}/report`, 'POST', { reason })
  }
}
