package com.daynew.sync

import com.sun.net.httpserver.HttpServer
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertThrows
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import java.net.InetSocketAddress
import java.nio.charset.StandardCharsets
import java.security.MessageDigest
import java.time.Instant
import java.util.concurrent.ConcurrentHashMap

class S3ClientTest {
    @Test
    fun `normalizeTarget adapts aliyun oss endpoint and auto-detects region`() {
        val target = S3Client.normalizeTarget(
            S3Config(
                endpoint = "oss-cn-hangzhou.aliyuncs.com",
                bucket = "my-daynew-bucket",
                region = "",
                prefix = "/DayNew",
                accessKeyId = "ak-test",
                accessKeySecret = "sk-test",
                forcePathStyle = false,
            ),
        )

        assertEquals("https", target.scheme)
        assertEquals("s3.oss-cn-hangzhou.aliyuncs.com", target.host)
        assertEquals("cn-hangzhou", target.region)
        assertEquals("DayNew/", target.prefix)
        assertFalse(target.usePathStyle)

        val r2 = S3Client.normalizeTarget(
            S3Config(
                endpoint = "https://acct123.r2.cloudflarestorage.com",
                bucket = "daynew",
                region = "",
                prefix = "",
                accessKeyId = "ak",
                accessKeySecret = "sk",
            ),
        )
        assertEquals("auto", r2.region)
        assertEquals("", r2.prefix)
        assertFalse(r2.usePathStyle)

        val local = S3Client.normalizeTarget(
            S3Config(
                endpoint = "http://127.0.0.1:9000",
                bucket = "daynew",
                region = "",
                prefix = "DayNew/",
                accessKeyId = "ak",
                accessKeySecret = "sk",
                forcePathStyle = false,
            ),
        )
        assertTrue(local.usePathStyle)
        assertEquals("us-east-1", local.region)
    }

    @Test
    fun `normalizeTarget rejects invalid bucket or missing credentials`() {
        assertThrows(IllegalArgumentException::class.java) {
            S3Client.normalizeTarget(S3Config("https://s3.oss-cn-hangzhou.aliyuncs.com", "bad/bucket", "", "DayNew/", "ak", "sk"))
        }
        assertThrows(IllegalArgumentException::class.java) {
            S3Client.normalizeTarget(S3Config("https://s3.oss-cn-hangzhou.aliyuncs.com", "bucket", "", "DayNew/", "", "sk"))
        }
    }

    @Test
    fun `buildSignedRequest produces valid SigV4 header and virtual-hosted url`() {
        val target = S3Client.normalizeTarget(
            S3Config(
                endpoint = "oss-cn-hangzhou.aliyuncs.com",
                bucket = "my-bucket",
                region = "",
                prefix = "DayNew/",
                accessKeyId = "ak-test",
                accessKeySecret = "sk-test",
            ),
        )

        val req = S3Client.buildSignedRequest(
            method = "GET",
            target = target,
            accessKeyId = "ak-test",
            accessKeySecret = "sk-test",
            objectKey = "",
            query = linkedMapOf("list-type" to "2", "prefix" to "DayNew/device-"),
            nowUtc = Instant.parse("2026-12-10T14:00:00Z"),
        )

        val auth = req.header("Authorization")!!
        assertTrue(
            auth.startsWith("AWS4-HMAC-SHA256 Credential=ak-test/20261210/cn-hangzhou/s3/aws4_request, SignedHeaders=host;x-amz-content-sha256;x-amz-date, Signature="),
            "Unexpected Authorization: $auth",
        )
        assertEquals("my-bucket.s3.oss-cn-hangzhou.aliyuncs.com", req.url.host)
        assertEquals("my-bucket.s3.oss-cn-hangzhou.aliyuncs.com", req.header("Host"))
    }

    @Test
    fun `parseListObjectsV2Xml parses namespaced entries and pagination token`() {
        val xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <ListBucketResult xmlns="http://s3.amazonaws.com/doc/2006-03-01/">
              <Name>my-bucket</Name>
              <Prefix>DayNew/device-</Prefix>
              <IsTruncated>true</IsTruncated>
              <NextContinuationToken>tok-123</NextContinuationToken>
              <Contents>
                <Key>DayNew/device-win-01.json.gz</Key>
                <ETag>"etag-w1"</ETag>
              </Contents>
              <Contents>
                <Key>DayNew/nested/device-ignore.json.gz</Key>
                <ETag>"etag-ign"</ETag>
              </Contents>
            </ListBucketResult>
        """.trimIndent()

        val page = S3Client.parseListObjectsV2Xml(xml, "DayNew/")
        assertEquals(1, page.entries.size)
        assertEquals(PropfindEntry("device-win-01.json.gz", "\"etag-w1\""), page.entries[0])
        assertEquals("tok-123", page.nextContinuationToken)

        val finalPage = S3Client.parseListObjectsV2Xml("<ListBucketResult><IsTruncated>false</IsTruncated></ListBucketResult>", "DayNew/")
        assertTrue(finalPage.entries.isEmpty())
        assertNull(finalPage.nextContinuationToken)
    }

    @Test
    fun `end to end testConnection, pullRemoteSnapshots, etag skip, and pushDeviceSnapshot`() {
        val objects = ConcurrentHashMap<String, Pair<ByteArray, String>>()
        val peerSnapshot = DeviceSnapshotDto(
            version = 1,
            deviceId = "win-peer",
            snapshotHlc = "0000017999990001-win-peer",
            store = StoreDto(
                schedules = listOf(
                    ScheduleDto(
                        id = "task-from-win",
                        title = "来自电脑端的测试日程",
                        hlc = "0000017999990001-win-peer",
                    ),
                ),
            ),
        )
        objects["test-bucket/DayNew/device-win-peer.json.gz"] =
            WebDavClient.serializeSnapshotGzip(peerSnapshot) to "\"win-etag-1\""

        val server = HttpServer.create(InetSocketAddress("127.0.0.1", 0), 0)
        server.createContext("/") { ex ->
            val auth = ex.requestHeaders.getFirst("Authorization")
            if (auth == null || !auth.startsWith("AWS4-HMAC-SHA256 ")) {
                ex.sendResponseHeaders(403, -1)
                ex.close()
                return@createContext
            }

            val path = ex.requestURI.rawPath.trimStart('/')
            val rawQuery = ex.requestURI.rawQuery.orEmpty()
            val queryParams = rawQuery.split('&')
                .filter { it.isNotEmpty() }
                .associate { part ->
                    val idx = part.indexOf('=')
                    if (idx >= 0) part.substring(0, idx) to java.net.URLDecoder.decode(part.substring(idx + 1), StandardCharsets.UTF_8)
                    else part to ""
                }

            when {
                ex.requestMethod == "GET" && queryParams["list-type"] == "2" -> {
                    val prefix = queryParams["prefix"].orEmpty()
                    val bucketPrefix = "test-bucket/"
                    val sb = StringBuilder(
                        """<?xml version="1.0" encoding="UTF-8"?><ListBucketResult xmlns="http://s3.amazonaws.com/doc/2006-03-01/"><IsTruncated>false</IsTruncated>""",
                    )
                    for ((k, v) in objects) {
                        if (k.startsWith(bucketPrefix)) {
                            val objKey = k.substring(bucketPrefix.length)
                            if (prefix.isEmpty() || objKey.startsWith(prefix)) {
                                sb.append("<Contents><Key>$objKey</Key><ETag>${v.second}</ETag></Contents>")
                            }
                        }
                    }
                    sb.append("</ListBucketResult>")
                    val bytes = sb.toString().toByteArray(StandardCharsets.UTF_8)
                    ex.responseHeaders.add("Content-Type", "application/xml")
                    ex.sendResponseHeaders(200, bytes.size.toLong())
                    ex.responseBody.use { it.write(bytes) }
                }

                ex.requestMethod == "PUT" -> {
                    val body = ex.requestBody.readBytes()
                    val hashHex = MessageDigest.getInstance("SHA-256").digest(body)
                        .take(8).joinToString("") { "%02x".format(it) }
                    val etag = "\"$hashHex\""
                    objects[path] = body to etag
                    ex.responseHeaders.add("ETag", etag)
                    ex.sendResponseHeaders(200, -1)
                    ex.close()
                }

                ex.requestMethod == "GET" -> {
                    val entry = objects[path]
                    if (entry != null) {
                        ex.responseHeaders.add("ETag", entry.second)
                        ex.sendResponseHeaders(200, entry.first.size.toLong())
                        ex.responseBody.use { it.write(entry.first) }
                    } else {
                        ex.sendResponseHeaders(404, -1)
                        ex.close()
                    }
                }

                else -> {
                    ex.sendResponseHeaders(405, -1)
                    ex.close()
                }
            }
        }
        server.start()

        try {
            val client = S3Client()
            val cfg = S3Config(
                endpoint = "http://127.0.0.1:${server.address.port}",
                bucket = "test-bucket",
                region = "cn-hangzhou",
                prefix = "DayNew/",
                accessKeyId = "ak-local",
                accessKeySecret = "sk-local",
                forcePathStyle = true,
            )

            val conn = client.testConnection(cfg)
            assertTrue(conn.ok, conn.message)

            val pull1 = client.pullRemoteSnapshots(cfg, ownDeviceId = "android-01")
            assertEquals(1, pull1.remoteDeviceFilesCount)
            assertEquals(1, pull1.peers.size)
            assertFalse(pull1.ownFileExistsOnServer)
            assertEquals("来自电脑端的测试日程", pull1.peers[0].snapshot.store.schedules[0].title)

            val ownSnap = DeviceSnapshotDto(
                version = 1,
                deviceId = "android-01",
                snapshotHlc = "0000017999990002-android-01",
                store = StoreDto(),
            )
            client.pushDeviceSnapshot(cfg, ownSnap)
            assertTrue(objects.containsKey("test-bucket/DayNew/device-android-01.json.gz"))

            val pull2 = client.pullRemoteSnapshots(
                cfg = cfg,
                ownDeviceId = "android-01",
                cachedPeerEtags = mapOf(pull1.peers[0].fileName to pull1.peers[0].eTag),
            )
            assertEquals(1, pull2.remoteDeviceFilesCount)
            assertTrue(pull2.ownFileExistsOnServer)
            assertTrue(pull2.peers.isEmpty())
        } finally {
            server.stop(0)
        }
    }
}
