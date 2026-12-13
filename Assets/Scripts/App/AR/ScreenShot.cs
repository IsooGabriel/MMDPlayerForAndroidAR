
using MMDPlayerForVR.PmxImporter;
using MMDPlayerForVR.Services;
using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using VContainer;

namespace MMDPlayerForVR
{
    public class ScreenShot : MonoBehaviour
    {
        public GameObject[] exclusivityObjects;
        public GameObject sampleParent;
        public AspectRatioFitter aspectRatioFitter;
        public RawImage sample;
        public float sampleDisplayTime = 0.7f;

        private const string AlbumFolder = "Pictures/MMD4AR";

        [SerializeField]
        private PmxRuntimeLoader _pmxRuntimeLoader;
        [SerializeField]
        private PlayerLogService _playerLogService;

        private AndroidGallerySaver _gallerySaver;
        private AndroidShutterSound _shutterSound;
        private float _timer = 0;


        [Inject]
        public void Inject(PmxRuntimeLoader pmxRuntimeLoader, PlayerLogService playerLogService)
        {
            if (pmxRuntimeLoader != null)
            {
                _pmxRuntimeLoader = pmxRuntimeLoader;
            }
            if (playerLogService != null)
            {
                _playerLogService = playerLogService;

            }
        }

        public void OnScreenShot()
        {
            foreach (GameObject obj in exclusivityObjects)
            {
                obj.SetActive(false);
            }

            try
            {
                _playerLogService.Log("[Photo]開始");

                ShutterSoundPlay();
                _playerLogService.Log("[Photo]音");
                Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
                byte[] png;
                string fileName;
                string path;
                string error;
                try
                {
                    _playerLogService.Log("[Photo]エンコード");
                    DisplayPhotoSample(tex);
                    png = tex.EncodeToPNG();

                    _playerLogService.Log("[Photo]名前作る");
                    fileName = $"MMD4AR_{_pmxRuntimeLoader.pmxName}" +
                                        $"_{Path.GetFileNameWithoutExtension(_pmxRuntimeLoader.vmdFilePath)}" +
                                        $"_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png";

                    path = Path.Combine(Application.persistentDataPath, fileName);

                    _playerLogService.Log("[Photo]tmp保存");
                    File.WriteAllBytes(path, png);
                    _gallerySaver.TrySave(png, fileName, out error);
                    if (error != null)
                    {
                        _playerLogService.LogError(error);
                    }
                }
                finally
                {
                    Destroy(tex); // 必ず破棄する(しないとメモリリーク)
                }
                _playerLogService.Log($"Saved: {path} ({png.Length} bytes)");
            }
            catch (Exception e)
            {
                _playerLogService.LogError($"[Photo] {e}");
            }
            finally
            {
                foreach (GameObject obj in exclusivityObjects)
                {
                    obj.SetActive(true);
                }
            }
        }

        private void DisplayPhotoSample(Texture2D texture)
        {
            _timer = sampleDisplayTime;
            sampleParent.SetActive(true);
            sample.texture = texture;
            aspectRatioFitter.aspectRatio = (float)texture.width / texture.height;
        }

        public bool TrySave(byte[] png, string fileName, out string error)
        {
            return _gallerySaver.TrySave(png, fileName, out error);
        }

        private void Start()
        {
            _gallerySaver = new AndroidGallerySaver();
            _shutterSound = new AndroidShutterSound();
        }

        public void ShutterSoundPlay()
        {
            _shutterSound.Play();
        }

        private void OnDestroy()
        {
            _shutterSound?.Dispose();
        }

        private void Update()
        {
            if (_timer < 0)
            {
                return;
            }

            _timer -= Time.deltaTime;

            if (_timer < 0)
            {
                sample.texture = null;
                sampleParent.SetActive(false);
            }
        }
    }
}
