import { View, Text, ScrollView, Image } from '@tarojs/components'
import Taro, {
  useDidShow,
  usePullDownRefresh,
  useReachBottom,
  useShareAppMessage,
  useShareTimeline
} from '@tarojs/taro'
import { useCallback, useRef, useState } from 'react'
import { MOODS, MOOD_LABEL, formatTime, listLetters, listMine, useMock, type Letter } from '../../services/api'
import logo from '../../assets/logo.png'
import './index.scss'

/** 每页条数，与后端 pageSize 上限保持一致 */
const PAGE_SIZE = 20
/** 本地缓存键前缀，按情绪筛选分键，如 letters:cache:all */
const CACHE_PREFIX = 'letters:cache:'
/** 上次查看「我的投递」的时间，用来判断有没有新回信 */
const NOTIFY_KEY = 'notify:lastSeen'
/** 「我的」在 tabBar 里的序号 */
const MINE_TAB_INDEX = 1

/** 把时间字符串转成时间戳，解析不出来按 0 处理 */
function toTimestamp(value: string): number {
  const time = new Date(value).getTime()
  return Number.isNaN(time) ? 0 : time
}

/** 检查有没有新回信，有就在「我的」上挂个徽标；任何异常都静默，不影响首页加载 */
async function checkUnreadReplies() {
  try {
    // H5 预览等环境可能没有这些接口，先判断再调用
    if (typeof Taro.setTabBarBadge !== 'function') {
      return
    }
    const data = await listMine()
    let latest = 0
    data.items.forEach(item => {
      const time = toTimestamp(item.lastReplyAt || '')
      if (time > latest) {
        latest = time
      }
    })
    if (latest === 0) {
      return
    }
    const seen = toTimestamp(String(Taro.getStorageSync(NOTIFY_KEY) || ''))
    if (latest > seen) {
      await Taro.setTabBarBadge({ index: MINE_TAB_INDEX, text: '新' })
      return
    }
    if (typeof Taro.removeTabBarBadge === 'function') {
      await Taro.removeTabBarBadge({ index: MINE_TAB_INDEX })
    }
  } catch (err) {
    // 徽标只是提醒，取不到就当没有新回信
  }
}

/** 读取某个情绪筛选下的本地缓存，读不到就返回空数组 */
function readCache(mood: string): Letter[] {
  try {
    const raw = Taro.getStorageSync(CACHE_PREFIX + mood)
    if (raw && Array.isArray(raw)) {
      return raw as Letter[]
    }
  } catch (err) {
    // 缓存损坏时当作没有缓存
    return []
  }
  return []
}

/** 写入本地缓存，失败不影响主流程 */
function writeCache(mood: string, items: Letter[]) {
  try {
    Taro.setStorageSync(CACHE_PREFIX + mood, items)
  } catch (err) {
    // 缓存写入失败（如超限）忽略即可
  }
}

export default function Index() {
  const [mood, setMood] = useState('all')
  const [letters, setLetters] = useState<Letter[]>([])
  const [loading, setLoading] = useState(true)
  const [loadingMore, setLoadingMore] = useState(false)
  const [hasMore, setHasMore] = useState(false)
  const [page, setPage] = useState(1)
  const [error, setError] = useState('')
  // 请求序号：切换情绪或刷新时递增，丢弃过期请求的结果
  const requestId = useRef(0)

  // 用缓存填充列表，返回是否命中缓存
  const applyCache = (nextMood: string): boolean => {
    const cached = readCache(nextMood)
    if (cached.length === 0) {
      // 没有缓存时清空旧列表，避免显示上一个筛选的内容
      setLetters([])
      setHasMore(false)
      setPage(1)
      return false
    }
    setLetters(cached)
    setHasMore(cached.length >= PAGE_SIZE)
    // 缓存里可能已经包含多页数据，页码跟着回退到对应位置
    setPage(Math.max(1, Math.ceil(cached.length / PAGE_SIZE)))
    return true
  }

  const load = useCallback(async (nextMood: string) => {
    const current = requestId.current + 1
    requestId.current = current

    // 先上缓存，命中则直接展示，不出现空白与骨架屏
    const hitCache = applyCache(nextMood)
    setLoading(!hitCache)
    setLoadingMore(false)
    setError('')

    try {
      const data = await listLetters({ mood: nextMood, page: 1, pageSize: PAGE_SIZE })
      if (requestId.current !== current) {
        return
      }
      setLetters(data.items)
      setPage(1)
      setHasMore(data.hasMore)
      writeCache(nextMood, data.items)
    } catch (err) {
      if (requestId.current !== current) {
        return
      }
      setError(err instanceof Error ? err.message : '加载失败，请稍后再试')
      // 请求失败时保留缓存内容，没有缓存才清空
      if (!hitCache) {
        setLetters([])
      }
    } finally {
      if (requestId.current === current) {
        setLoading(false)
      }
    }
  }, [])

  useDidShow(() => {
    load(mood)
    // 顺带看看有没有新回信，失败也不影响列表
    checkUnreadReplies()
  })

  usePullDownRefresh(async () => {
    await load(mood)
    Taro.stopPullDownRefresh()
  })

  // 上拉触底：还有下一页时请求并追加，按 id 去重
  const loadMore = async () => {
    if (loading || loadingMore || !hasMore) {
      return
    }
    const current = requestId.current
    const nextPage = page + 1
    setLoadingMore(true)
    try {
      const data = await listLetters({ mood, page: nextPage, pageSize: PAGE_SIZE })
      if (requestId.current !== current) {
        return
      }
      const merged = letters.slice()
      data.items.forEach(item => {
        let exists = false
        for (let i = 0; i < merged.length; i++) {
          if (merged[i].id === item.id) {
            exists = true
            break
          }
        }
        if (!exists) {
          merged.push(item)
        }
      })
      setLetters(merged)
      setPage(nextPage)
      setHasMore(data.hasMore)
      writeCache(mood, merged)
    } catch (err) {
      if (requestId.current === current) {
        setError(err instanceof Error ? err.message : '加载失败，请稍后再试')
      }
    } finally {
      setLoadingMore(false)
    }
  }

  useReachBottom(() => {
    loadMore()
  })

  // 转发给好友或群聊
  useShareAppMessage(() => ({
    title: '悦途信箱 · 有些话，说给陌生人听',
    path: '/pages/index/index'
  }))

  // 分享到朋友圈
  useShareTimeline(() => ({
    title: '悦途信箱 · 有些话，说给陌生人听'
  }))

  const handleMood = (key: string) => {
    if (key === mood) {
      return
    }
    setMood(key)
    setPage(1)
    setLoadingMore(false)
    load(key)
  }

  const openLetter = (id: number) => {
    Taro.navigateTo({ url: `/pages/detail/index?id=${id}` })
  }

  return (
    <View className='wall'>
      <View className='wall__header'>
        <View className='wall__brand'>
          <Image className='wall__logo' src={logo} mode='aspectFill' />
          <View className='wall__brand-text'>
            <Text className='wall__title'>悦途信箱</Text>
            <Text className='wall__subtitle'>把心事投进旅途里的信箱，总有人会替你收下</Text>
            {useMock && <Text className='wall__badge'>预览数据</Text>}
          </View>
        </View>
      </View>

      <ScrollView className='mood-bar' scrollX enableFlex>
        <View className='mood-bar__inner'>
          {MOODS.map(item => (
            <View
              key={item.key}
              className={mood === item.key ? 'mood-chip mood-chip--active' : 'mood-chip'}
              onClick={() => handleMood(item.key)}
            >
              <Text className='mood-chip__text'>{item.label}</Text>
            </View>
          ))}
        </View>
      </ScrollView>

      {/* 首屏无缓存时用骨架卡片占位 */}
      {loading && letters.length === 0 && (
        <View className='skeleton-list'>
          {[0, 1, 2].map(item => (
            <View key={item} className='skeleton-card'>
              <View className='skeleton-card__top'>
                <View className='skeleton-block skeleton-block--name' />
                <View className='skeleton-block skeleton-block--tag' />
              </View>
              <View className='skeleton-block skeleton-block--line' />
              <View className='skeleton-block skeleton-block--line' />
              <View className='skeleton-block skeleton-block--line skeleton-block--short' />
            </View>
          ))}
        </View>
      )}

      {error && (
        <View className='wall__hint wall__hint--inline'>
          <Text className='wall__hint-text'>{error}</Text>
          <View className='wall__retry' onClick={() => load(mood)}>
            <Text className='wall__retry-text'>重新打开</Text>
          </View>
        </View>
      )}

      {!loading && !error && letters.length === 0 && (
        <View className='wall__hint'>
          <Text className='wall__hint-text'>这个信箱还是空的，做第一个投信的人吧</Text>
        </View>
      )}

      <View className='letter-list'>
        {letters.map(letter => (
          <View key={letter.id} className='letter-card' onClick={() => openLetter(letter.id)}>
            <View className='letter-card__top'>
              <Text className='letter-card__nickname'>{letter.nickname}</Text>
              <View className={`mood-tag mood-tag--${letter.mood}`}>
                <Text className='mood-tag__text'>{MOOD_LABEL[letter.mood] || '心情'}</Text>
              </View>
            </View>
            <Text className='letter-card__content'>{letter.content}</Text>
            <View className='letter-card__meta'>
              <Text className='letter-card__time'>{formatTime(letter.createdAt)}</Text>
              <View className='letter-card__stats'>
                <Text className='letter-card__stat'>{letter.likeCount} 人收下</Text>
                <Text className='letter-card__stat'>{letter.replyCount} 封回信</Text>
              </View>
            </View>
          </View>
        ))}
      </View>

      {/* 上拉加载状态提示 */}
      {letters.length > 0 && (loadingMore || !hasMore) && (
        <View className='list-footer'>
          <Text className='list-footer__text'>{loadingMore ? '加载中…' : '已经到底了'}</Text>
        </View>
      )}

      <View className='wall__fab' onClick={() => Taro.navigateTo({ url: '/pages/write/index' })}>
        <Text className='wall__fab-text'>写一封信</Text>
      </View>
    </View>
  )
}
