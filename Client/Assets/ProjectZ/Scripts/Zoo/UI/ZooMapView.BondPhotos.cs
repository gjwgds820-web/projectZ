using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform photoViewer;
        RawImage bondPhoto;
        Text photoNumber, albumButton;
        string[] animalPhotos;
        int photoIndex;
        bool shutter;

        // Keep each player's and each temporary preview's pictures beside its own park.
        string PhotoDirectory => Path.Combine(Path.GetDirectoryName(ZooTravel.ParkPath), "Album", bonded.id);

        // Only inspect the disk when a panel is opened, never during the once-per-second HUD update.
        void RefreshAlbumCaption()
        {
            try { SetAlbumCount(ZooPhotoAlbum.Files(PhotoDirectory).Count()); }
            catch (Exception e) when (PhotoError(e)) { albumButton.text = Word("내 사진첩","My album"); }
        }

        void SetAlbumCount(int count) =>
            albumButton.text = Word($"내 사진첩 {count:N0}장", $"My album ({count:N0})");

        void StartBondPhoto()
        {
            if (shutter || !resident || !BondPanelOpen) return;
            StartCoroutine(CaptureBondPhoto(resident));
        }

        IEnumerator CaptureBondPhoto(ZooResident subject)
        {
            shutter = true;
            bool hide = false;
            var overlay = bondShade;
            try
            {
                if (!following || flying)
                {
                    following = true;
                    Fly(subject.transform.position, navigation.minZoom);
                    yield return new WaitForSecondsRealtime(.5f);
                }
                if (!subject || !overlay || overlay != bondShade || !isActiveAndEnabled || !canvas.enabled) yield break;
                canvas.enabled = false;
                hide = true;
                yield return new WaitForEndOfFrame();
                if (subject && overlay && overlay == bondShade && isActiveAndEnabled) SaveBondPhoto(subject);
            }
            finally
            {
                if (canvas && hide && isActiveAndEnabled) canvas.enabled = true;
                shutter = false;
            }
        }

        void SaveBondPhoto(ZooResident subject)
        {
            Texture2D image = null;
            RenderTexture before = RenderTexture.active;
            string staging = null;
            try
            {
                // Crop the actual rendered view around the selected animal, excluding the map HUD.
                RenderTexture.active = view.targetTexture;
                int w = view.pixelWidth, h = view.pixelHeight;
                float radius = herd.Radius(subject.Animal);
                Vector3 center = view.WorldToScreenPoint(subject.transform.position + Vector3.up * radius * .65f);
                int size = Mathf.Min(1024, w, h, Mathf.CeilToInt(h * Mathf.Clamp(3 * radius / view.orthographicSize, .42f, .97f)));
                var crop = new Rect(Mathf.Clamp(Mathf.RoundToInt(center.x) - size / 2, 0, w - size),
                    Mathf.Clamp(Mathf.RoundToInt(center.y) - size / 2, 0, h - size), size, size);
                if (size < 32 || center.z <= 0 || !crop.Contains(center)) throw new IOException("Subject is out of view.");
                image = new Texture2D(size, size, TextureFormat.RGB24, false);
                image.ReadPixels(crop, 0, 0, false);
                Directory.CreateDirectory(PhotoDirectory);
                string output = Path.Combine(PhotoDirectory, DateTime.UtcNow.Ticks + ".jpg");
                staging = output + ".tmp";
                File.WriteAllBytes(staging, image.EncodeToJPG(93));
                File.Move(staging, output);
                staging = null;
                OpenBondAlbum();
            }
            catch (Exception e) when (PhotoError(e))
            {
                BackFromBond();
                Notify(Word("사진을 저장하지 못했어요. 다시 시도해 주세요", "Photo not saved. Please retry."));
            }
            finally
            {
                if (image) Destroy(image);
                RenderTexture.active = before;
                if (staging != null) try { File.Delete(staging); } catch (Exception e) when (PhotoError(e)) { }
            }
        }

        static bool PhotoError(Exception e) => e is IOException or UnauthorizedAccessException or UnityException or ArgumentException or NotSupportedException;

        void OpenBondAlbum()
        {
            if (!BondPanelOpen || photoViewer) return;
            try
            {
                animalPhotos = ZooPhotoAlbum.Files(PhotoDirectory).ToArray();
                Array.Sort(animalPhotos, StringComparer.Ordinal);
                SetAlbumCount(animalPhotos.Length);
            }
            catch (Exception e) when (PhotoError(e))
            {
                BackFromBond();
                Notify(Word("사진첩을 열 수 없어요", "Cannot open album"));
                return;
            }
            bondBox.gameObject.SetActive(false);
            bool empty = animalPhotos.Length == 0;
            int height = empty ? 340 : 566;
            int header = height / 2 - 37;
            photoViewer = Panel(bondShade, "Photo album", Mid, 0, 0, 484, height, Cream, 28);
            Action(photoViewer, () => { });
            FitBondPhoto();
            var photoName = Copy(photoViewer, AnimalName, -30, header, 350, 40, 25, Forest, TextAnchor.MiddleCenter);
            ZooPortraits.ShowSex(photoName, bonded.Female);
            var close = Panel(photoViewer, "Close album", Mid, 201, header, 47, 47, Mist, 22);
            Glyph(close, ZooIcon.Cross, 0, 0, 22, Forest);
            Action(close, CloseBondAlbum);
            if (empty)
            {
                var circle = Panel(photoViewer, "Empty album", Mid, 0, 58, 73, 73, Mist, 37, true);
                Glyph(circle, ZooIcon.Focus, 0, 0, 42, Emerald);
                Copy(photoViewer, Word("직접 찍은 사진이 아직 없어요", "You haven't taken any photos yet"),
                    0, -9, 436, 38, 23, Ink, TextAnchor.MiddleCenter);
                Copy(photoViewer, Word("손님이 찍은 사진은 내 사진첩에 저장되지 않아요.", "Guest photos aren't saved in your album."),
                    0, -46, 450, 36, 17, Forest, TextAnchor.MiddleCenter, false);
                ButtonAt(photoViewer, "Take first photo", Word("첫 사진 찍기", "Take first photo"), ZooIcon.Focus,
                    0, -111, 296, 62, Emerald, Color.white, () => { CloseBondAlbum(); StartBondPhoto(); }, 21);
                return;
            }
            bondPhoto = Picture(photoViewer, 0, 0, 424);
            bondPhoto.texture = null;
            photoNumber = Copy(photoViewer, "", 0, -244, 185, 41, 18, Forest, TextAnchor.MiddleCenter);
            if (animalPhotos.Length > 1)
            {
                var previous = ButtonAt(photoViewer, "Older", Word("이전","Older"), ZooIcon.Arrow, -151, -244, 128, 46,
                    Mist, Forest, () => ViewBondPhoto(photoIndex - 1), 18);
                previous.transform.parent.GetComponentInChildren<ZooGlyph>().rectTransform.localEulerAngles =
                    new Vector3(0, 0, 180);
                ButtonAt(photoViewer, "Newer", Word("다음","Newer"), ZooIcon.Arrow, 151, -244, 128, 46,
                    Mist, Forest, () => ViewBondPhoto(photoIndex + 1), 18);
            }
            ViewBondPhoto(animalPhotos.Length - 1);
        }

        void FitBondPhoto() => photoViewer.localScale = Vector3.one *
            Mathf.Min(1, (safe.rect.width - 24) / 484, (safe.rect.height - 24) / photoViewer.sizeDelta.y);

        void ViewBondPhoto(int index)
        {
            photoIndex = (index + animalPhotos.Length) % animalPhotos.Length;
            if (bondPhoto.texture) Destroy(bondPhoto.texture);
            var photo = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                if (!photo.LoadImage(File.ReadAllBytes(animalPhotos[photoIndex]), true)) throw new IOException("Invalid photo");
                bondPhoto.texture = photo;
                photoNumber.text = $"{photoIndex + 1} / {animalPhotos.Length}";
            }
            catch (Exception e) when (PhotoError(e))
            {
                Destroy(photo);
                bondPhoto.texture = null;
                photoNumber.text = Word("사진 읽기 실패", "Cannot load photo");
            }
        }

        void CloseBondAlbum()
        {
            if (!photoViewer) return;
            if (bondPhoto && bondPhoto.texture) Destroy(bondPhoto.texture);
            bondPhoto = null;
            photoViewer.gameObject.SetActive(false);
            Destroy(photoViewer.gameObject);
            photoViewer = null;
            animalPhotos = null;
            if (bondBox) bondBox.gameObject.SetActive(true);
        }
    }

    public static class ZooPhotoAlbum
    {
        // Visitor reactions are session statistics. Only completed, player-captured JPEGs
        // in this animal's own folder can contribute to the album or its counter.
        public static IEnumerable<string> Files(string directory) => Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.jpg", SearchOption.TopDirectoryOnly)
            : Array.Empty<string>();
    }
}
